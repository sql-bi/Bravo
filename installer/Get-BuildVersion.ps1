<#
.SYNOPSIS
    Returns the build version of the current commit, which is also the version of its installer packages.

.DESCRIPTION
    Nerdbank.GitVersioning computes the version in an MSBuild target, from version.json and the Git history. The
    script runs the ReadBuildVersion target of Bravo.Installer.wixproj and returns an object with two properties:

        Version       The semantic version, which is in the package file names and the window title.
        FileVersion   The application file version, which is the ProductVersion of the packages.

    The script builds nothing. The target comes from a NuGet package, and a restore of Bravo.slnx doesn't include
    the installer project, so the script restores the project first (-restore).

.PARAMETER PublicRelease
    $true for a public release, whose semantic version has no commit suffix, or $false for any other build, whose
    semantic version ends with the commit ID. If you omit the parameter, the branch decides, as version.json
    configures.
#>
[CmdletBinding()]
param([bool] $PublicRelease)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$project = Join-Path $PSScriptRoot 'Bravo.Installer.wixproj'
$arguments = @($project, '-restore', '-t:ReadBuildVersion', '-getProperty:BravoVersion', '-getProperty:BravoFileVersion')
if ($PSBoundParameters.ContainsKey('PublicRelease')) {
    $arguments += "-p:PublicRelease=$($PublicRelease.ToString().ToLowerInvariant())"
}

$output = dotnet msbuild @arguments
if ($LASTEXITCODE -ne 0) {
    throw "Couldn't read the build version. dotnet msbuild exited with code $LASTEXITCODE.`n$output"
}

$properties = ($output | ConvertFrom-Json).Properties
[pscustomobject]@{
    Version     = $properties.BravoVersion
    FileVersion = $properties.BravoFileVersion
}
