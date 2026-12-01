<#
.SYNOPSIS
Switches a Unity project between the FlexCore version pinned in its Packages/manifest.json and this local checkout.

.DESCRIPTION
A folder in Packages/<name> overrides the manifest entry with the same name. "on" junctions every package under
unity/ that the project's manifest references into the project's Packages/ folder, "off" removes those junctions.
Nothing gets committed: the junction paths are gitignored in the project, and packages-lock.json, which Unity
rewrites to "embedded" while a package is local, is hidden from git with skip-worktree until "off".

.EXAMPLE
.\flexcore-link.ps1 D:\_Data\the-artistocrats\project-darkie on
.\flexcore-link.ps1 D:\_Data\the-artistocrats\project-darkie off
.\flexcore-link.ps1 D:\_Data\the-artistocrats\project-darkie
#>
param(
    [Parameter(Mandatory = $true, Position = 0)][string]$Project,
    [Parameter(Position = 1)][ValidateSet('on', 'off', 'status')][string]$Mode = 'status'
)
$ErrorActionPreference = 'Stop'

$unityDir = (Resolve-Path (Join-Path $PSScriptRoot '..\unity')).Path
$packagesDir = Join-Path $Project 'Packages'
$manifestPath = Join-Path $packagesDir 'manifest.json'
$lockPath = 'Packages/packages-lock.json'
if (-not (Test-Path $manifestPath)) { throw "No Packages/manifest.json in $Project" }

# Only the packages this project's manifest references; a project that doesn't use a package never gets it linked.
$referenced = (Get-Content $manifestPath -Raw | ConvertFrom-Json).dependencies.PSObject.Properties.Name
$names = @(Get-ChildItem $unityDir -Directory |
    Where-Object { Test-Path (Join-Path $_.FullName 'package.json') } |
    ForEach-Object { $_.Name } |
    Where-Object { $referenced -contains $_ })
if ($names.Count -eq 0) { throw "$manifestPath references no package under $unityDir" }

function Test-Junction([string]$path) {
    (Test-Path $path) -and [bool]((Get-Item $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)
}

switch ($Mode) {
    'on' {
        foreach ($name in $names) {
            $link = Join-Path $packagesDir $name
            if (Test-Junction $link) { continue }
            if (Test-Path $link) { throw "$link is a real folder, not a junction. Move it away first." }
            git -C $Project check-ignore -q "Packages/$name"
            if ($LASTEXITCODE -ne 0) { throw "Packages/$name is not gitignored in $Project. Add it first, so the junction can't be committed." }
            New-Item -ItemType Junction -Path $link -Target (Join-Path $unityDir $name) | Out-Null
        }
        git -C $Project update-index --skip-worktree $lockPath
    }
    'off' {
        foreach ($name in $names) {
            $link = Join-Path $packagesDir $name
            # Directory.Delete on a junction removes only the link. Remove-Item -Recurse on PowerShell 5.1 can delete the target's files.
            if (Test-Junction $link) { [IO.Directory]::Delete($link, $false) }
        }
        git -C $Project update-index --no-skip-worktree $lockPath
        Write-Host "packages-lock.json is visible to git again. Unity rewrites it to the pinned version on its next package resolve; until then it shows as modified."
    }
}

foreach ($name in $names) {
    $link = Join-Path $packagesDir $name
    if (Test-Junction $link) { Write-Host "$name : LOCAL -> $((Get-Item $link -Force).Target)" }
    else { Write-Host "$name : pinned in manifest.json" }
}
