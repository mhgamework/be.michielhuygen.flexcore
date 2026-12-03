# be.michielhuygen.flexcore.generators

Prebuilt Roslyn source generators for FlexCore. Source: `dotnet/FlexSourceGenerators` in this repo; `dotnet publish` in `FlexGenerators/FlexGenerators` writes the DLLs here. Never edit them by hand.

## Files

| file | Unity import | role |
|---|---|---|
| `FlexGenerators.dll` | labels `RoslynAnalyzer`, `RunOnlyOnAssembliesWithReference`; no platforms | the generators, passed to the compiler as `-analyzer:` |
| `FlexGenerators.Contracts.dll` | label `RoslynAnalyzer`; no platforms | the generators' dependency, loaded inside the compiler |
| `Plugins/FlexGenerators.Contracts.dll` | plain plugin (Editor + Any) | compile reference for game code: `[GeneratorRule]`, `IGenRule`, `[UseGeneratorRules]` |
| `be.michielhuygen.FlexSourceGenerators.asmdef` + `Dummy.cs` | asmdef, `autoReferenced: false` | the generators run only on assemblies that reference this asmdef; `Dummy.cs` is there so it compiles to an assembly |

## Why Contracts is here twice

- Roslyn resolves a generator's dependencies only from the other analyzer files, never from the project's references. Without the root copy, `FlexGenerators.dll` fails to load.
- Unity never references a `RoslynAnalyzer` DLL from game assemblies, and never passes a plain plugin to the compiler. One file can't do both.
- Both copies are the same build. Rules compile against the plugin copy; the generator runs them with its own copy, and `RuleAssemblyLoadContext` maps the Contracts name to it, so `IGenRule` is one type on both sides.

## Publishing

- `dotnet publish` copies `FlexGenerators.dll` and both Contracts copies; keep the two Contracts copies identical.
- Stop Hot Reload first: its `CodePatcherCLI` keeps the DLLs open.
- Commit the DLLs with the source change, then tag a release.
