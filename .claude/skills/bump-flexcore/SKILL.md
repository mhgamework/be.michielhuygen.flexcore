---
name: bump-flexcore
description: Release FlexCore from origin/master. "bump flexcore" bumps the patch version (0.x.y -> 0.x.y+1); "bump flexcore minor" bumps the minor version (0.x.y -> 0.x+1.0). Bumps every unity/*/package.json, commits "Release vX.Y.Z", tags vX.Y.Z and pushes both to origin/master.
---

# Bump FlexCore

The user saying "bump flexcore" (patch) or "bump flexcore minor" (minor) is the go-ahead to push the release to origin/master. Do not ask again.

The tool (`dotnet/FlexBump`) releases what is on **origin/master**, from a temporary worktree: the current checkout, its branch and any unpushed work are not part of the release and are not touched.

1. Pick the part: `patch` for "bump flexcore", `minor` for "bump flexcore minor". Any other wording (major, a specific version): ask.
2. Dry run, from the flexcore repo root:
   ```
   dotnet run --project dotnet/FlexBump -- <patch|minor> --dry-run
   ```
   It prints the version change and the commits since the last tag. "nothing to release" or any other error: report it and stop.
3. Write a one-line summary of the user-visible changes from that commit list, the way earlier releases read (`git tag -n1 -l "v*"`), e.g. `source rules work under Hot Reload, Local Packages switcher`.
4. Release:
   ```
   dotnet run --project dotnet/FlexBump -- <patch|minor> --message "<summary>"
   ```
   A rejected push (origin/master moved since the fetch) leaves nothing behind: run step 2 again.
5. Report the new tag and its commit. Upgrading a game is a separate change in that game's `Packages/manifest.json` (`#vOLD` -> `#vNEW`), not part of this skill: offer it, don't do it.
