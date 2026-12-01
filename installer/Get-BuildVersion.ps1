<#
.SYNOPSIS
    Returns the version that a build of the current commit has, which is the version of its installer packages.

.DESCRIPTION
    Nerdbank.GitVersioning computes the version from version.json and from the git history, in an MSBuild
    target. The script runs the ReadBuildVersion target of Bravo.Installer.wixproj and returns:

        Version       the semantic version, used in the package file names and in the window title
        FileVersion   the file version of the application files, which is the ProductVersion of the packages

    Nothing is built. The target comes from a NuGet package, so the script restores the installer project
    first (-restore): the project is not in Bravo.slnx, and a restore or a build of the solution skips it.

.PARAMETER PublicRelease
    $true for a public release, whose semantic version has no commit suffix; $false for any other build, whose
    semantic version ends with the commit ID. When the parameter is omitted, the branch decides, as version.json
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
    throw "The version of the build could not be read: dotnet msbuild ended with the exit code $LASTEXITCODE.`n$output"
}

$properties = ($output | ConvertFrom-Json).Properties
[pscustomobject]@{
    Version     = $properties.BravoVersion
    FileVersion = $properties.BravoFileVersion
}
