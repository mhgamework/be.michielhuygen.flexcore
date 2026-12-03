# be.michielhuygen.flexcore
Core shared library for flex related projects, for now a catch all monorepo/multiproject thing

## Layout
```
unity/<package>/   one folder per Unity (UPM) package: package.json, asmdefs, .meta files committed
  be.michielhuygen.flexcore/             source package (SumTypes rule assembly)
  be.michielhuygen.flexcore.generators/  prebuilt Roslyn generator/analyzer DLLs only
dotnet/            pure .NET projects. Unity never sees these.
  FlexSourceGenerators/   generator + analyzer source (FlexSourceGenerators.sln)
```

### Source generators
The generator source lives in `dotnet/FlexSourceGenerators`, its DLLs in the separate `be.michielhuygen.flexcore.generators` package (layout: that package's README), so source and DLLs of one assembly never mix in one package.
- Rebuild: `dotnet publish` in `dotnet/FlexSourceGenerators/FlexGenerators/FlexGenerators` (or `publishToUnity.ps1`). It copies the DLLs + PDBs into the generators package; commit them with the source change and tag a release.
- Generators run only on assemblies that reference the `be.michielhuygen.FlexSourceGenerators` asmdef (`RunOnlyOnAssembliesWithReference`). A game that doesn't reference it is unaffected.
- The asmdef name and every `.meta` GUID are the ones Darkie used, so existing asmdef references keep working.
- Hot Reload's CodePatcherCLI keeps the generator DLLs open: stop Hot Reload before publishing.
- Hot Reload runs the generators itself, in a single-file exe where the runtime's assemblies have no file (`Assembly.Location` is empty). Generators never build references from their own process's paths; source rules compile against the BCL and Contracts references of the assembly being compiled.
- Known: `SourceRuleGeneratorTests.Runs_GeneratorRule_From_Target_Source` and `Attribute_Fields_Are_Visible_To_Rules` already failed before the move.

### Shared SourceRules (rule assemblies)
A SourceRule (`[GeneratorRule] IGenRule`) in an assembly's own source runs on that assembly. To share rules, put them in their own asmdef (`noEngineReferences`, precompiled reference `FlexGenerators.Contracts.dll` only, rule classes `public`). A consuming assembly references that asmdef and names the rules it wants:
```
[assembly: UseGeneratorRules(typeof(SumTypeRule), typeof(SumExpandRule))]
```
Only the named types run, and only their assemblies are loaded (from bytes, reloaded when the file changes, so editing a rule is a normal recompile; under Hot Reload a rule assembly is a project reference without a file, and its compilation is emitted in memory). Referencing a rule assembly alone runs nothing. A rule runs on every assembly that names it, so it generates only for types from source (`ITypeInfo.IsFromSource`) and reads the rest. A named rule that can't load or run is error `FLEXSR001`. A source rule file is compiled on its own against the BCL and Contracts only, so a game type or namespace in it does not resolve: error `FLEXSR002` at that line of the rule file. A source rule that throws is error `FLEXSR003` at the rule; the other rules still run. Any other source-rule failure is warning `FLEXSR000`. Source rules are compiled in memory once per rule set (hash of the rule texts) and reused while the texts are unchanged.

### Sum types (`unity/be.michielhuygen.flexcore/SumTypes`)
Rule assembly `be.michielhuygen.flexcore.SumTypes`: `[SumTypeUnion]` / `[SumTypeCollectPartials]` sum types, `[SumDispatch]` / `[SumSwitchTemplate]` dispatch, `[SumExpandFieldsWIP]` / `[SumExpandVariantsWIP]` / `[SumExpandVariantsToAssemblyWIP]` expands, `SumDeriveWIP` recipes. To use it, an asmdef references `be.michielhuygen.flexcore.SumTypes` and `be.michielhuygen.FlexSourceGenerators` and names the rules with `[assembly: UseGeneratorRules(typeof(SumTypeRule), typeof(SumExpandRule))]`. Examples: `SumTypes/Examples` (Editor-only, compiled only when Collections and Burst are present), each file with a static `Example()`.

Unity rules that keep the .NET side out of the games:
- A game imports only the `?path=` folder of its git dependency, so nothing outside `unity/<package>/` reaches Unity.
- Inside a package, Unity ignores folders ending in `~` (e.g. `Source~`) or starting with `.`.
- Never put a `.csproj` next to Unity sources outside a `~` folder: its `obj/*.cs` files get imported and break compilation.
- Commit the `.meta` files. Git packages are read-only in the games, so Unity can't create them there.
- A package is either all source or all prebuilt DLLs, never both for the same assembly.

## Using it from a game
Pin a release tag in the game's `Packages/manifest.json`:
```
"be.michielhuygen.flexcore": "git+ssh://git@github.com/mhgamework/be.michielhuygen.flexcore.git?path=/unity/be.michielhuygen.flexcore#vX.Y.Z",
"be.michielhuygen.flexcore.generators": "git+ssh://git@github.com/mhgamework/be.michielhuygen.flexcore.git?path=/unity/be.michielhuygen.flexcore.generators#vX.Y.Z"
```
Unity fetches it with the `git` on PATH, so the machine's SSH key needs read access to this repo (CI agents too).

Releases are `vX.Y.Z` tags, one tag for all packages. Bump `version` in each `package.json` to match. Upgrading a game is editing the `#tag`.
