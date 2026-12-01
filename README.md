# be.michielhuygen.flexcore
Core shared library for flex related projects, for now a catch all monorepo/multiproject thing

## Layout
```
unity/<package>/   one folder per Unity (UPM) package: package.json, asmdefs, .meta files committed
  be.michielhuygen.flexcore/             source package
  be.michielhuygen.flexcore.generators/  prebuilt Roslyn generator/analyzer DLLs only
tools/             scripts, e.g. flexcore-link.ps1
dotnet/            pure .NET projects. Unity never sees these.
  FlexSourceGenerators/   generator + analyzer source (FlexSourceGenerators.sln)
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

## Editing FlexCore live from a game
Clone this repo anywhere, then:
```
tools\flexcore-link.ps1 <path-to-game> on       # junction this checkout's packages into <game>/Packages/
tools\flexcore-link.ps1 <path-to-game> off      # back to the pinned tag
tools\flexcore-link.ps1 <path-to-game>          # status
```
A folder in `Packages/<name>` overrides the manifest entry with the same name, so nothing in the game changes:
- the junction path is gitignored in the game,
- `packages-lock.json`, which Unity rewrites to `embedded` while local, is hidden with `git update-index --skip-worktree` until `off`. While it is hidden, a `git pull` that changes the lock file stops with a "would be overwritten" error: run `off`, pull, `on`.

While local, the editor title shows `[FlexCore LOCAL]` and the console logs one warning per session. Commit and tag FlexCore changes here, then bump the game's `#tag`.
