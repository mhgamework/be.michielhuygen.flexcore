# SourceRuleGenerator: design decisions

`SourceRuleGenerator` (an `IIncrementalGenerator` in `FlexGenerators.dll`) lets game code write codegen as plain C# classes (`[GeneratorRule] IGenRule`). On every compile it compiles those rules in memory, inside the compiler, and runs them on the compilation. Rules emit source through `IGenContext`.

**Data.** A rule set is a few files (Darkie core: 5 source rules) plus the named rule types. One compiled rule assembly per rule set lives as long as the compiler process. The generator writes it; each compile's rules read it.

**Hosts.** The same generator DLL runs in three hosts, and every decision below has to hold in all three:
- **Unity's Bee:** csc with `/shared`. References are files.
- **Hot Reload's `CodePatcherCLI.exe`:** a single-file .NET app. Its runtime assemblies have no file on disk, and it compiles in a Roslyn workspace.
- **The IDE (Rider):** also a Roslyn workspace.

In a workspace, a project reference is a `CompilationReference`, not a file.

Paths: `Gen` = [`FlexGenerators/FlexGenerators/InlineSourceSystems/SourceRuleGenerator.cs`](FlexGenerators/FlexGenerators/InlineSourceSystems/SourceRuleGenerator.cs), `Contracts` = [`FlexGenerators/FlexGenerators.Contracts/`](FlexGenerators/FlexGenerators.Contracts/), `Tests` = `FlexGenerators/FlexGenerators.Tests/InlineSourceSystems/`, `Pkg` = `unity/be.michielhuygen.flexcore.generators/`.

## Rule authoring

**1. Rules are C# source, compiled by the generator.**
- **Why:** a rule edit is a normal recompile. No rule-DLL build, no publish, no editor restart.
- **Where:** `Gen:Initialize` (`ForAttributeWithMetadataName("FlexGenerators.Contracts.GeneratorRuleAttribute")` → file paths), `Gen:CompileAndExecute`.
- **Rejected:** rules prebuilt as a DLL and passed as `AdditionalFile` (`PluginBasedGenerator`). Only the stale docs and the commented-out `PluginRuleGeneratorTests` remain. Why it was dropped is unverified.

**2. Rules compile against BCL + Contracts only, never the game's types.**
- **Why:** a rule must not depend on the assembly it generates for, which would be circular (`Contracts/README.md`, "No Target Type Dependencies"). Few references also keep the rule compile small (PR #4).
- **Consequence:** a game type or `using` of a game namespace in a rule file does not resolve. That is error `FLEXSR002` at that line (#22).
- **Where:** `Gen:RuleReferences`.

**3. Rules see `IGenContext` / `ITypeInfo` wrappers, not Roslyn symbols.**
- **Why:** Contracts is `netstandard2.0` with no Roslyn dependency, so rule code also compiles as plain Unity game code against `Pkg/Plugins/FlexGenerators.Contracts.dll`. The code comment gives a second reason, "avoid type loading issues", not detailed further.
- **Where:** `Contracts/IGenContext.cs`, `RoslynGenContext.cs`, `RoslynTypeInfo.cs`.

**4. Shared rules are opt-in per assembly: `[assembly: UseGeneratorRules(typeof(R), ...)]`.**
- Only the named types load and run. Referencing a rule assembly alone runs nothing.
- Naming a rule declared in the assembly itself is an error: it already runs there as a source rule.
- **Why:** rules are reused across games (sum types), with no surprise generation, and the generator only loads assemblies that are named.
- **Where:** `Gen:RunNamedRules`, `Contracts/UseGeneratorRulesAttribute.cs`. Tests: `ReferencedRuleTests`.
- **Rejected:** scanning all references for rules (an earlier iteration, per the transcript).

**5. `ITypeInfo.IsFromSource`: generate only for types declared in this compilation.**
- **Why:** `GetAllTypes` / `GetTypesWithAttribute` walk `compilation.GlobalNamespace`, which includes referenced assemblies. A rule runs on every assembly that names it, so without the filter it would regenerate upstream types and produce duplicate definitions.
- **Where:** `Contracts/IGenContext.cs:ITypeInfo.IsFromSource`, `RoslynTypeInfo.IsFromSource`. Test: `ReferencedRuleTests` (its "Upstream" assembly).

**6. A rule assembly is its own asmdef: `noEngineReferences`, precompiled reference `FlexGenerators.Contracts.dll` only, rule classes `public`.**
- **Why:** the generator reflects over the named public types and loads the assembly inside the compiler. Unity engine assemblies can't be resolved there (unverified: inferred from the load context falling back to `Default`).
- The SumTypes asmdef doesn't reference the generators asmdef, so its rules don't also run on themselves (inferred from the asmdef, not documented).
- **Where:** `unity/be.michielhuygen.flexcore/SumTypes/be.michielhuygen.flexcore.SumTypes.asmdef`, root `README.md` "Shared SourceRules".

## Compilation and references

**7. The rule compilation reuses the compilation's own rule syntax trees, found by file path. They are not re-parsed from text.**
- **Why:**
  - It sees in-compile text at the game assembly's language version.
  - A rule compile error carries a location that is valid in the game compilation, so it can be reported at its line in the rule file (PR #11). The texts are used only for the cache key (#14).
- The whole file is compiled, not just the rule class (TODO in `Gen`).
- **Where:** `Gen:CompileAndExecute` (`trees`), `Gen:CompileRuleAssembly`.

**8. Rule references come from `compilation.References` (`mscorlib`, `netstandard`, `System`, `System.*` + Contracts), never from the generator's own process (PR #4).**
- **Issue:** in Hot Reload's single-file `CodePatcherCLI.exe`, `typeof(object).Assembly.Location` is `""` and `TRUSTED_PLATFORM_ASSEMBLIES` is empty. `CreateFromFile("")` threw, so source rules generated nothing, and patches failed with `CS0103: The name 'Generated' does not exist`.
- The "Contracts assembly has no location" throw is gone. A compilation without Contracts is an explicit error (`FLEXSR000`).
- **Rule:** no generator code builds references or paths from its own process (`Assembly.Location`, TPA). Root `README.md` says so too.
- **Where:** `Gen:RuleReferences`, `Gen:IsBclAssembly`. Test: `SourceRuleReferenceTests`. The published DLL was also checked in an offline single-file host (PR #11).
- **Rejected:**
  - Process paths (`Assembly.Location` + TPA): before PR #4.
  - All host references: Darkie `5d39695d9` (~400 refs; costs time, lets rules bind to game types). It was reverted 2 min later in `bceb6626b`; the reason for the revert is unverified.

## Loading and type identity

**9. `RuleAssemblyLoadContext` maps the Contracts name to the generator's own loaded Contracts. Everything else falls back to `AssemblyLoadContext.Default`.**
- **Why:** `IGenRule` / `IGenContext` must be one type on both sides. Otherwise `typeof(IGenRule).IsAssignableFrom` is false and the cast fails.
- Contracts is matched by simple name only, so the analyzer copy and the plugin copy must be the same build (#17).
- **Where:** `Gen:RuleAssemblyLoadContext.Load`.

**10. Rule load contexts are collectible, so the generator targets `net5.0`, not `netstandard2.0`.**
- **Why** (code comment): the generator's own Contracts sits in a collectible context, so rule assemblies must be collectible too. `isCollectible: true` needs `net5.0`.
- Collectible contexts let an evicted or stale rule assembly be unloaded (#12, #13, #14).
- **Where:** `Gen` class doc, `FlexGenerators.csproj` `TargetFramework`.

**11. No `typeof(Contracts type)` in static initializers or static constructors of the generator.**
- **Why:** the code comment says it crashes. The mechanism is unverified, likely that Contracts isn't resolvable yet when the generator type loads.
- **Where:** comment at the top of `Gen`.

**12. A named rule assembly that is a file is loaded from bytes, cached by path + last-write time, and its old context is unloaded on change.**
- **Why:** the DLL is never locked, so Unity or the IDE can rewrite it. A rebuilt rule assembly is picked up on the next compile, with no restart.
- **Where:** `Gen:LoadReferenced`, `ReferencedRuleAssemblies`.
- `.ref.dll` → falls back to `X.dll` next to it, because a reference assembly has no method bodies to run (`Gen:ImplementationPath`). This is defensive: Unity hasn't been seen passing a `.ref.dll`.

**13. A named rule assembly that is a `CompilationReference` is emitted to memory, once per `Compilation` object, and cached in a `ConditionalWeakTable<Compilation, Assembly>` (PR #4).**
- **Issue:** in a Roslyn workspace a project reference has no file. Before the fix: `FLEXSR001 ... no file for its assembly`.
  - **Hot Reload (Darkie):** patches failed with `CS8795` / `CS1061` (`GetKind`, `WithRadius`, `Area()` missing).
  - **Rider (`flexcoreunityexample`):** the SumTypes package is a local `file:` package, so its csproj is a `ProjectReference`, and `Area()` / `WithRadius` showed as missing. A game hits this once it names rules while FlexCore is switched to a local checkout.
- **Why the weak table:** the workspace reuses the `Compilation` object while the project is unchanged. The entry, and its collectible context, die with the compilation, so no explicit eviction is needed.
- **Where:** `Gen:LoadCompiled`, `CompiledReferences`, the reference `switch` in `Gen:RunNamedRules`. Test: `ReferencedRuleTests.Runs_Named_Rules_From_A_Referenced_Compilation`.

## Caching and perf

**14. The compiled source-rule assembly is cached per rule set (PR #3).**
- **Design:** the key is SHA256 of the language version + the rule texts sorted ordinally (order-independent). LRU with 16 entries; evicted contexts are `Unload()`ed.
- A rule set that fails to compile is not cached, so its `FLEXSR002` errors come back on every run until the rule is fixed (PR #11).
- **Issue:** before, every compile parsed, compiled, emitted and loaded the rules into a new context, even when no rule changed.
- **Measured** (Darkie core, 5 rules, warm server): 0.29–0.33 s → 0.14–0.18 s per compile; a miss costs 0.66 s.
- **Where:** `Gen:RuleSetKey`, `CompiledRuleAssemblies`, `CompiledRuleOrder`, `MaxCompiledRuleAssemblies`. Test: `SourceRuleCacheTests`.

**15. The caches are static, so they live exactly as long as the compiler process.**
- Unity's Bee runs csc with `/shared`, through the VBCSCompiler server, and sets no keepalive. Roslyn's documented default shuts the server down after 10 min idle (the shutdown itself was not observed).
- Cold compile, fresh process: 0.15 s with or without the cache. The hash costs nothing measurable.

## Packaging and Unity integration

**16. Prebuilt DLLs ship in a separate UPM package (`Pkg`); the source lives in `dotnet/`, outside any Unity package.**
- **Why:**
  - Source and DLLs of one assembly never share a package.
  - A `.csproj` next to Unity sources gets its `obj/*.cs` imported, which breaks compilation.
  - Games import only the `?path=` folder.
- The asmdef name and `.meta` GUIDs are the ones Darkie used, so existing references keep working. PDB `.meta` files are committed because git packages are read-only.
- **Where:** root `README.md` "Source generators", `Pkg/README.md`.

**17. Contracts ships twice: `Pkg/FlexGenerators.Contracts.dll` (label `RoslynAnalyzer`) and `Pkg/Plugins/FlexGenerators.Contracts.dll` (a plain plugin).**
- **Why:**
  - Roslyn resolves a generator's dependencies only from the other analyzer files. Without the root copy, `FlexGenerators.dll` fails to load.
  - Unity never references a `RoslynAnalyzer` DLL from game code and never passes a plain plugin to csc, so one file can't do both jobs.
  - Both copies must be the same build (#9).
- **Where:** `FlexGenerators.csproj` target `CopyToUnityPackage` (runs after `dotnet publish`).

**18. `FlexGenerators.dll` is labelled `RunOnlyOnAssembliesWithReference` + asmdef `be.michielhuygen.FlexSourceGenerators` (`autoReferenced: false`, with `Dummy.cs` so it compiles).**
- **Why:** generators run only on assemblies that opt in. A game or asmdef that doesn't reference the asmdef is unaffected.
- **Where:** `Pkg/FlexGenerators.dll.meta`, `Pkg/be.michielhuygen.FlexSourceGenerators.asmdef`.

## Tooling (Hot Reload, IDE)

**19. Hot Reload and the IDE run the generators themselves, so the generator assumes no files (#8) and no file references (#13).**
- The fix was verified in Unity on Hot Reload 1.13.0 (Darkie `fixed1`), and in Rider on `flexcoreunityexample`.
- STTC on 1.13.19 already patched against source-rule output on v0.2.0, before the fix. Why that version behaves differently is unverified. 1.13.19 was not re-tested with the fix.

**20. Release the generator DLLs before `dotnet publish`.**
- **Why:** the publish copy fails while the DLLs are held open:
  - Hot Reload's `CodePatcherCLI` keeps them open: stop Hot Reload first.
  - An open `flexcoreunityexample` editor keeps them loaded: close it first.
- **Where:** `Pkg/README.md` "Publishing", root `README.md`.

**21. Debug the generator from the IDE with the `DebugRoslynComponent` profile on `FlexGenerators.Sample`.**
- **Where:** `FlexGenerators/FlexGenerators/Properties/launchSettings.json`.

## Diagnostics

**22. Failures become diagnostics at the failing place, never a generator crash. `TargetInvocationException` is unwrapped to the rule's own exception.**

| id | severity | when | location |
|---|---|---|---|
| `FLEXSR001` | error | a named rule can't be found, loaded or run, isn't a `[GeneratorRule] IGenRule`, or is declared in the assembly itself | none |
| `FLEXSR002` | error | a source rule doesn't compile (typically a game type, #2); max 20 per run | that line of the rule file |
| `FLEXSR003` | error | a source rule throws; the other rules still run | the rule's declaration |
| `FLEXSR000` | warning | any other source-rule failure (e.g. the compilation doesn't reference Contracts) | none |

- **Issue:**
  - Failures used to be swallowed (PR #7).
  - After that, any source-rule failure failed the whole set with one `FLEXSR000` and no location. It surfaced elsewhere as `CS0246` where the generated types are used. The first throwing rule also stopped the rest (PR #11).
- Syntax errors in a rule file get no `FLEXSR002`: the compiler already reports them, and a second report would be a duplicate.
- Errors, not warnings, because naming a rule or writing a rule file is deliberate. A broken rule file that nothing uses now fails the build (PR #11).
- **Where:** `Gen:ReportFailure`, `RuleDoesNotCompile`, `RuleThrew`, `MaxReportedRuleErrors`, the per-rule try in `RunNamedRules` / `RunRuleTypes`. Tests: `SourceRuleFailureTests`.

**23. Rules report their own diagnostics with their own IDs** (e.g. sum types `SUM020`, `SUM021`) through `IGenContext.ReportDiagnostic(severity, id, message, symbol)`, located on the type, field, method or property.

## Open issues / known gaps

- **Syntax trees with no file path are dropped.** `CompileAndExecute` skips an empty path, so `Runs_GeneratorRule_From_Target_Source` and `Attribute_Fields_Are_Visible_To_Rules` fail ("Extracted 0 source texts"). Confirmed by running them; they failed before the move too.
- **Nothing is incremental.** The pipeline is `CompilationProvider.Combine(ruleFiles)`, so it runs on every compile. The remaining ~0.15 s/compile is the rules' own `GetAllTypes` walk over the compilation and its references. Next step: a source-types-only query in `IGenContext`.
- **The whole rule file is compiled**, not just the `[GeneratorRule]` class. A helper in the same file that touches game code fails the rule set (`FLEXSR002`).
- **`ENABLE_DEBUG_LOGGING = true`:** every compile emits `FLEXSRDEBUG` info diagnostics, and `SourceRuleCacheTests` detects a cache hit by the debug text "Rule assembly cache hit".
- **The cache key ignores references.** The same rule texts in two compilations with different BCL references reuse the first compile. The impact is unverified and likely nil.
- **The cache dies with the compiler server** (10 min idle), and the next compile pays the full rule compile.
- **Hot Reload 1.13.19 is untested with the fix.**
- **Stale docs:** `Contracts/README.md` and `InlineSourceSystems/PLUGIN_DESIGN.md`, `PLUGIN_SYSTEM.md`, `DYNAMIC_COMPILATION_GUIDE.md` still describe the DLL-plugin flow.
