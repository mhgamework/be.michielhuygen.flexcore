# be.michielhuygen.flexcore
Core shared library for flex related projects, for now a catch all monorepo/multiproject thing

## Layout
```
unity/<package>/   one folder per Unity (UPM) package: package.json, asmdefs, .meta files committed
  be.michielhuygen.flexcore/             source package (SumTypes rule assembly, Local Packages editor window)
  be.michielhuygen.flexcore.generators/  prebuilt Roslyn generator/analyzer DLLs only
  be.mhgamework.multibrowser/            MultiBrowser: editor-only project browser (IMGUI + UI Toolkit windows), opt-in per game
dotnet/            pure .NET projects. Unity never sees these.
  FlexSourceGenerators/   generator + analyzer source (FlexSourceGenerators.sln)
  FlexLocalPackages/      the Local Packages switcher as a command, for agents and scripts
  FlexBump/               release command: bump the package versions on origin/master, tag, push
flexcoreunityexample/     Unity project that uses the packages straight from unity/, to try and test FlexCore without a game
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
Rule assembly `be.michielhuygen.flexcore.SumTypes`: `[SumTypeUnion]` / `[SumTypeCollectPartials]` / `[SumTypeTagged]` sum types, `[SumDispatch]` / `[SumSwitchTemplate]` dispatch, `[SumExpandFieldsWIP]` / `[SumExpandVariantsWIP]` / `[SumExpandVariantsToAssemblyWIP]` expands, `SumDeriveWIP` recipes. To use it, an asmdef references `be.michielhuygen.flexcore.SumTypes` and `be.michielhuygen.FlexSourceGenerators` and names the rules with `[assembly: UseGeneratorRules(typeof(SumTypeRule), typeof(SumExpandRule))]`. Examples: `SumTypes/Examples` (Editor-only, compiled only when Collections and Burst are present), each file with a static `Example()`.

`[SumTypeTagged(typeof(I), KindField = "Type")]` is for a struct that can't be a union: variants that hold class references, or a savegamed layout that must not change. The struct keeps its own enum kind field and one field per variant, named like the enum member it belongs to (side by side, nothing overlaps, so managed variants are allowed). The rule only writes the bodies of its instance `[SumDispatch]` / `[SumSwitchTemplate]` methods. Error logging is the same as a union's: an enum member without a field goes to the default case and logs "Unknown kind", so give every dispatched kind a field (an empty struct for "no order"). Example: `Activity` in `SumTypes/Examples/SumTypeUnified.cs`. No `Types`, `GetKind`, conversions, `ToString` or `Equals` are generated. Tests: `FlexGenerators.Tests/InlineSourceSystems/SumTypeRuleTests.cs` builds the rule from this package's source.

`[SumTypeUnion(typeof(I), MaxSizeBytes = N)]` (opt-in) generates `public const int MaxSizeBytes = N` on the union and a static constructor that logs an error when `UnsafeUtility.SizeOf` of the union is above it (runs on the first static member use, e.g. an implicit conversion). That is the union's one static constructor: its own static setup goes in an optional `static partial void OnStaticInit()`, called after the check. The FlexSourceGenerators checksum generator (`EcsChecksumCalculatorGen`) treats a `[SumTypeUnion]` as a discriminated union on its own, no `[EcsChecksumOptions(IsDiscriminatedUnion = true)]` needed: the discriminator is the generated `Types Type`, every field is a member.

Unity rules that keep the .NET side out of the games:
- A game imports only the `?path=` folder of its git dependency, so nothing outside `unity/<package>/` reaches Unity.
- Inside a package, Unity ignores folders ending in `~` (e.g. `Source~`) or starting with `.`.
- Never put a `.csproj` next to Unity sources outside a `~` folder: its `obj/*.cs` files get imported and break compilation.
- Commit the `.meta` files. Git packages are read-only in the games, so Unity can't create them there.
- A package is either all source or all prebuilt DLLs, never both for the same assembly.

### MultiBrowser (`unity/be.mhgamework.multibrowser`)
Editor-only project browser next to Unity's Project window: a shared core (catalogue, usages cache, search, `MultiBrowserController`) with an IMGUI and a UI Toolkit window. Opt-in: a game adds its own manifest line (below). The game is the host: it constructs `MultiBrowserController` with its `IDarkieDataProvider` and sets `MultiBrowserHost.Find` once per domain load; without a host the windows show "editor services not ready". Spec, rules for keeping it and mockups: `MultiBrowserSpec.md`, `CLAUDE.md` and `Documentation~/Mockups` in the package.

## Trying it in Unity: `flexcoreunityexample/`
A Unity project (6000.3.3f1) whose manifest points at the packages in this repo with `file:../../unity/<package>`, so every edit here shows up on the next compile: no tag, no git URL, no switching.
- `Assets/FlexCoreExample`: an assembly set up the way a game consumes FlexCore (references the rule assembly and `be.michielhuygen.FlexSourceGenerators`, names the rules). `Tests/`: EditMode tests on what the generators wrote.
- Package tests: the manifest lists `be.michielhuygen.flexcore` under `testables`, so tests in the package (a `Tests/` asmdef with the `UNITY_INCLUDE_TESTS` constraint) run here and never compile in a game.
- Collections, Burst and Mathematics are in the manifest, so `SumTypes/Examples` compiles here too.
- Headless, with no editor open on the project: `Unity.exe -batchmode -projectPath flexcoreunityexample -runTests -testPlatform EditMode -testResults <file.xml>`.
- Missing `.meta` files: `file:` packages are writable, so Unity creates any missing one in `unity/<package>/` and it shows in `git status`. Commit it; a game can't create it.
- While this project's editor is open, it keeps the generator DLLs loaded: close it before publishing them.
- `Library/`, `Temp/`, `Logs/`, `UserSettings/` and the generated `.csproj` / `.sln` stay local (`flexcoreunityexample/.gitignore`).

## Using it from a game
Pin a release tag in the game's `Packages/manifest.json`:
```
"be.michielhuygen.flexcore": "https://github.com/mhgamework/be.michielhuygen.flexcore.git?path=/unity/be.michielhuygen.flexcore#vX.Y.Z",
"be.michielhuygen.flexcore.generators": "https://github.com/mhgamework/be.michielhuygen.flexcore.git?path=/unity/be.michielhuygen.flexcore.generators#vX.Y.Z"
```
Optional, the project browser:
```
"be.mhgamework.multibrowser": "https://github.com/mhgamework/be.michielhuygen.flexcore.git?path=/unity/be.mhgamework.multibrowser#vX.Y.Z"
```
Unity fetches it over HTTPS with the `git` on PATH. The repo is public, so no GitHub account or SSH key is needed (CI agents too). A `git+ssh://` URL would fail on any machine without a registered SSH key.

Releases are `vX.Y.Z` tags, one tag for all packages, with `version` in each `package.json` to match. Upgrading a game is editing the `#tag`.

Release what is on origin/master (patch: 0.x.y -> 0.x.y+1, minor: 0.x.y -> 0.x+1.0):
```
dotnet run --project dotnet/FlexBump -- patch --message "<one-line summary>" [--dry-run]
dotnet run --project dotnet/FlexBump -- minor --message "<one-line summary>" [--dry-run]
```
It bumps every `unity/*/package.json`, commits `Release vX.Y.Z` with the commits since the last tag, tags `vX.Y.Z` (annotated) and pushes commit and tag in one atomic push. It works in a temporary worktree of origin/master, so your checkout and unpushed work are left alone; pull afterwards. In Claude Code: "bump flexcore" / "bump flexcore minor" (`.claude/skills/bump-flexcore`).

## Editing packages live from a game
Clone this repo (or any repo with Unity packages) anywhere, then in the game: **FlexCore > Local Packages**.
- **Checkouts on this machine**: add the clone's folder once. The list is per machine, in `%LOCALAPPDATA%\FlexCore\local-checkouts.json`, never in a repo; every `package.json` under a checkout is found by its `name`.
- **Packages in manifest.json**: one row per package a checkout has, with a Pinned / Local toggle. "show all" lists the rest of the manifest too.

The same from a shell, for agents and scripts (no Unity needed; an open editor picks the change up on focus):
```
dotnet run --project dotnet/FlexLocalPackages -- list <game>
dotnet run --project dotnet/FlexLocalPackages -- link <game> be.michielhuygen.flexcore
dotnet run --project dotnet/FlexLocalPackages -- unlink <game> be.michielhuygen.flexcore
dotnet run --project dotnet/FlexLocalPackages -- add-checkout <folder>
```

How it works: a folder in `Packages/<name>` overrides the manifest entry with the same name, so Local is a junction there to the checkout's package folder, and Pinned is no junction. The junction is the only state; the manifest never changes.
- The junction must never be committed. Local adds a comment and `/<name>/` to `Packages/.gitignore` when that line isn't there yet, then checks `git status` doesn't list the junction. The change shows in `git status`: commit it once. Pinned leaves the lines in place.
- Unity rewrites `Packages/packages-lock.json` to `embedded` while a package is local. That change stays visible in `git status`, on purpose: don't commit it. Switching back lets Unity write the pinned entry again; if the file is still modified with nothing local, the window offers "Restore committed lock file".
- Pinned removes the junction only, never the checkout's files.
- Hot Reload keeps generator DLLs loaded: restart it after switching `be.michielhuygen.flexcore.generators`.

While any package is local, the editor title shows `[LOCAL: <count>]` and the console logs one warning naming them (again when the set changes). Commit and tag FlexCore changes here, then bump the game's `#tag`.
