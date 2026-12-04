# MultiBrowser

Project browser window next to Unity's Project window, editor-only package `be.mhgamework.multibrowser`, namespace
`MHGameWork.MultiBrowser`: one shared core (`Editor/Core/`, assembly `be.mhgamework.multibrowser.Editor`), two front ends, each
referencing only the core (`Editor/Imgui/`, `be.mhgamework.multibrowser.Imgui.Editor`, menu `Window/Project Browser (IMGUI)`;
`Editor/Uitk/`, `be.mhgamework.multibrowser.Uitk.Editor`, menu `Window/Project Browser (UI Toolkit)`), tests (`Tests/Editor/`,
`be.mhgamework.multibrowser.Tests.Editor`). This file covers all of those folders.

The package lives in the FlexCore repo (`unity/be.mhgamework.multibrowser/`), released with FlexCore's `vX.Y.Z` tag; a game pins
it with `...be.michielhuygen.flexcore.git?path=/unity/be.mhgamework.multibrowser#vX.Y.Z` and edits it live through FlexCore >
Local Packages. The host is the game's editor code. In Darkie (repo `infested-realm`):
`Assets/Source/SpearHat/Editor/Features/MultiBrowser/DarkieDataProvider.cs` (Darkie's data), the registrations in
`DarkieEditorServiceProvider.cs`, and `DarkieEditorRoot.cs`, which sets `MultiBrowserHost.Find`, the one seam the windows use to
find the controller. `flexcoreunityexample` has no host: its windows show "editor services not ready", its tests run.

Code style: Darkie's `.claude/rules/csharp-style.md` and its gold-standard examples apply here too.

## The spec
[MultiBrowserSpec.md](MultiBrowserSpec.md) lists every known and documented requirement and decision for this feature. Its
intent: the code can be reimplemented from the spec alone, both windows and the core, with the same behaviour. The code is one
implementation of the spec; the spec is the reference.

- **Read it first** before changing behaviour in any of these folders.
- **Same commit:** a behaviour change updates the spec in the commit that makes it. A refactor that keeps behaviour leaves it.
- **New requirement** (from an editor test, a bug, an owner answer): add it with an ID in the existing scheme and the case that
  showed it, in one clause.
- **Decisions** keep their why and the rejected option.
- **Present tense**, what the feature does and why. No history, dates, commits, phases or "was / now". Code names only in the
  appendix.
- **Spec and code disagree:** report it, don't silently pick one. A requirement the code doesn't meet goes into "Not met yet" until
  it is fixed, then leaves that list.
- **Not in the spec:** plans, steps, status, open work. Those go in Darkie's task file `Assets/_Tasks/ProjectBrowserV2.md`.
- **Mockups** live in [Documentation~/Mockups](Documentation~/Mockups/README.md) (renders + sources); when a design changes on the
  Design canvas, refresh them from it.
