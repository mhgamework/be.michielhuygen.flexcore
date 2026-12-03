# be.michielhuygen.flexcore
Core shared library for flex related projects, for now a catch all monorepo/multiproject thing

## Layout
```
unity/<package>/   one folder per Unity (UPM) package: package.json, asmdefs, .meta files committed
  be.michielhuygen.flexcore/             source package
  be.michielhuygen.flexcore.generators/  prebuilt Roslyn generator/analyzer DLLs only
dotnet/            pure .NET projects. Unity never sees these.
  FlexSourceGenerators/   generator + analyzer source (FlexSourceGenerators.sln)
  FlexLocalPackages/      the Local Packages switcher as a command, for agents and scripts
```

### Source generators
The generator source lives in `dotnet/FlexSourceGenerators`, its DLLs in the separate `be.michielhuygen.flexcore.generators` package, so the source package can be linked locally without ever mixing source and DLLs of one assembly.
- Rebuild: `dotnet publish` in `dotnet/FlexSourceGenerators/FlexGenerators/FlexGenerators` (or `publishToUnity.ps1`). It copies the DLLs + PDBs into the generators package; commit them with the source change and tag a release.
- Generators run only on assemblies that reference the `be.michielhuygen.FlexSourceGenerators` asmdef (`RunOnlyOnAssembliesWithReference`). A game that doesn't reference it is unaffected.
- The asmdef name and every `.meta` GUID are the ones Darkie used, so existing asmdef references keep working.
- While the generators package is linked locally, the editor (and Hot Reload's CodePatcherCLI) keep the DLLs open: close them before publishing.
- Known: `SourceRuleGeneratorTests.Runs_GeneratorRule_From_Target_Source` and `Attribute_Fields_Are_Visible_To_Rules` already failed before the move.
Unity rules that keep the .NET side out of the games:
- A game imports only the `?path=` folder of its git dependency, so nothing outside `unity/<package>/` reaches Unity.
- Inside a package, Unity ignores folders ending in `~` (e.g. `Source~`) or starting with `.`.
- Never put a `.csproj` next to Unity sources outside a `~` folder: its `obj/*.cs` files get imported and break compilation.
- Commit the `.meta` files. Git packages are read-only in the games, so Unity can't create them there.
- A package is either all source or all prebuilt DLLs, never both for the same assembly.

## Using it from a game
Pin a release tag in the game's `Packages/manifest.json`:
```
"be.michielhuygen.flexcore": "git+ssh://git@github.com/Abstractular/be.michielhuygen.flexcore.git?path=/unity/be.michielhuygen.flexcore#v0.2.0",
"be.michielhuygen.flexcore.generators": "git+ssh://git@github.com/Abstractular/be.michielhuygen.flexcore.git?path=/unity/be.michielhuygen.flexcore.generators#v0.2.0"
```
Unity fetches it with the `git` on PATH, so the machine's SSH key needs read access to this repo (CI agents too).

Releases are `vX.Y.Z` tags, one tag for all packages. Bump `version` in each `package.json` to match. Upgrading a game is editing the `#tag` (FlexOps will do this nightly later).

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
