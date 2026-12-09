<#
.SYNOPSIS
    Tests the functions in release/Release.psm1 and the signature check in installer/Confirm-Signature.ps1.

.DESCRIPTION
    The script doesn't build, install, or publish anything. It writes only to a temporary folder, which it deletes
    when it ends. It runs on any computer with PowerShell 7, and it runs the signature checks only on Windows.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

Import-Module (Join-Path $PSScriptRoot '../Release.psm1') -Force

$script:Checks = 0

function Assert-Equal($Expected, $Actual, [string] $What) {
    $script:Checks++
    if ($Expected -cne $Actual) {
        throw "$What`n  expected: '$Expected'`n  actual:   '$Actual'"
    }
    Write-Host "    ok  $What = '$Actual'"
}

function Assert-True([bool] $Condition, [string] $What) {
    $script:Checks++
    if (-not $Condition) {
        throw "Not true: $What"
    }
    Write-Host "    ok  $What"
}

# Checks that the script block throws an error whose message contains the text.
function Assert-Fails([scriptblock] $Action, [string] $Text, [string] $What) {
    $script:Checks++
    $message = $null
    try {
        & $Action | Out-Null
    }
    catch {
        $message = $_.Exception.Message
    }
    if ($null -eq $message) {
        throw "Didn't throw: $What"
    }
    if (-not $message.Contains($Text)) {
        throw "$What`n  expected a message containing: '$Text'`n  actual message:                '$message'"
    }
    Write-Host "    ok  $What is rejected: $message"
}

function Write-Step([string] $Text) {
    Write-Host ''
    Write-Host "=== $Text"
}

$Repository = 'owner/repository'
$Download = "https://github.com/$Repository/releases/download/v1.1.0/Bravo.1.1.0.x64.msi"
$Changelog = "https://github.com/$Repository/releases"
$Files = @(Get-ReleaseFileName '1.1.0')
$Folder = Join-Path ([IO.Path]::GetTempPath()) "bravo-release-tests-$([guid]::NewGuid().ToString('N'))"
$Feed = Join-Path $Folder 'currentversion.json'

# Writes an update feed for release 1.1.0, file version 1.1.0.188. $Change replaces members with JSON values, and
# a member whose value is $null is left out.
function Write-Feed([hashtable] $Change = @{}) {
    $members = [ordered]@{
        version   = '"1.1.0.188"'
        download  = "`"$Download`""
        changelog = "`"$Changelog`""
    }
    foreach ($name in $Change.Keys) {
        $members[$name] = $Change[$name]
    }
    $pairs = foreach ($name in $members.Keys) {
        if ($null -ne $members[$name]) { "`"$name`": $($members[$name])" }
    }
    [IO.File]::WriteAllText($Feed, "{ $($pairs -join ', ') }", [Text.UTF8Encoding]::new($false))
}

# Checks the feed as release.yml checks the feed of release 1.1.0.
function Confirm-Feed([string[]] $FileName = $Files) {
    Confirm-UpdateFeed -Path $Feed -Version '1.1.0' -Repository $Repository -FileName $FileName
}

New-Item -ItemType Directory -Force $Folder | Out-Null
try {
    Write-Step 'The release files have the names that installed versions request'
    # The file names of the 1.0.14 release.
    $expected = @(
        'Bravo.1.0.14.x64.msi'
        'Bravo.1.0.14.x64-userinstaller.msi'
        'Bravo.1.0.14.x64-portable.zip'
        'Bravo.1.0.14.x64-frameworkdependent.msi'
        'Bravo.1.0.14.x64-frameworkdependent-userinstaller.msi'
        'Bravo.1.0.14.x64-frameworkdependent-portable.zip'
    )
    Assert-Equal ($expected -join ' ') (@(Get-ReleaseFileName '1.0.14') -join ' ') 'the release file names'
    Assert-Equal 'Bravo.1.1.0-beta.1.x64.msi' @(Get-ReleaseFileName '1.1.0-beta.1')[0] 'the per-machine package name of a preview'

    Write-Step 'The download list links to every release file'
    $list = New-DownloadList -Version '1.1.0' -Repository $Repository
    foreach ($name in $Files) {
        Assert-True ($list.Contains("(https://github.com/$Repository/releases/download/v1.1.0/$name)")) "the download list links to $name"
    }
    Assert-True ($list.StartsWith('## Download')) 'the download list starts with its heading'

    Write-Step 'New-UpdateFeed writes the feed that installed versions read'
    New-UpdateFeed -Path $Feed -Version '1.1.0' -FileVersion '1.1.0.188' -Repository $Repository
    Assert-Equal ([byte][char] '{') ([IO.File]::ReadAllBytes($Feed)[0]) 'the first byte of the feed, which has no byte order mark'
    $document = Get-Content $Feed -Raw | ConvertFrom-Json
    Assert-Equal 'channel version download changelog' ($document.PSObject.Properties.Name -join ' ') 'the feed members'
    Assert-Equal '1.1.0.188' $document.version 'the feed version, which is the file version'
    Assert-Equal $Download $document.download 'the download URL, which points to the self-contained per-machine package'
    Assert-Equal $Changelog $document.changelog 'the changelog URL'
    Confirm-Feed
    Assert-True $true 'Confirm-UpdateFeed accepts the feed'

    # A dry run writes the feed of a version with a commit suffix.
    $dryRunVersion = '1.1.0-beta.1.g2a1aeb53b7'
    New-UpdateFeed -Path $Feed -Version $dryRunVersion -FileVersion '1.1.0.60' -Repository $Repository
    Confirm-UpdateFeed -Path $Feed -Version $dryRunVersion -Repository $Repository -FileName (Get-ReleaseFileName $dryRunVersion)
    Assert-True $true 'Confirm-UpdateFeed accepts the feed of a dry run'

    Write-Step "Confirm-UpdateFeed rejects a feed that installed versions can't use"
    [IO.File]::WriteAllText($Feed, '[]', [Text.UTF8Encoding]::new($false))
    Assert-Fails { Confirm-Feed } "type 'Object'" 'a feed that is a JSON array'

    Write-Feed @{ download = $null }
    Assert-Fails { Confirm-Feed } "no string member named 'download'" 'a feed without a download URL'

    Write-Feed @{ version = '1.1' }
    Assert-Fails { Confirm-Feed } "no string member named 'version'" 'a version that is a JSON number'

    Write-Feed @{ changelog = 'null' }
    Assert-Fails { Confirm-Feed } "no string member named 'changelog'" 'a changelog URL that is null'

    Write-Feed @{ version = '"1.1.0"' }
    Assert-Fails { Confirm-Feed } "doesn't have four numeric components" 'a version with three components'

    Write-Feed @{ version = '"1.1.0-beta.1"' }
    Assert-Fails { Confirm-Feed } "doesn't have four numeric components" 'a semantic version'

    Write-Feed @{ version = '"1.1.0.99999999999"' }
    Assert-Fails { Confirm-Feed } "doesn't have four numeric components" 'a version with a component that is too large'

    Write-Feed @{ version = '"1.0.9999.1"' }
    Assert-Fails { Confirm-Feed } 'is lower than 1.1.0.0' 'a 1.0 version'

    Write-Feed @{ changelog = "`"http://github.com/$Repository/releases`"" }
    Assert-Fails { Confirm-Feed } "changelog URL in the update feed isn't an https URL on github.com" 'a changelog URL over http'

    Write-Feed @{ changelog = '"https://example.com/releases"' }
    Assert-Fails { Confirm-Feed } "changelog URL in the update feed isn't an https URL on github.com" 'a changelog URL on another site'

    Write-Feed @{ download = '"Bravo.1.1.0.x64.msi"' }
    Assert-Fails { Confirm-Feed } "download URL in the update feed isn't an https URL on github.com" 'a download URL that is relative'

    Write-Feed @{ download = "`"https://github.com/$Repository/releases/download/v1.0.14/Bravo.1.1.0.x64.msi`"" }
    Assert-Fails { Confirm-Feed } "isn't in release v1.1.0 of $Repository" 'a download URL in another release'

    Write-Feed @{ download = "`"https://github.com/$Repository/releases/download/v1.1.0/Bravo.1.1.0.x64-userinstaller.msi`"" }
    Assert-Fails { Confirm-Feed } 'request Bravo.1.1.0.x64-userinstaller-userinstaller.msi' 'a download URL that is the per-user package'

    Write-Feed
    Assert-Fails { Confirm-Feed ($Files -ne 'Bravo.1.1.0.x64-frameworkdependent-portable.zip') } 'Bravo.1.1.0.x64-frameworkdependent-portable.zip' 'a release without one of the six files'

    if ($IsWindows) {
        Write-Step 'Confirm-Signature.ps1 checks signatures'
        $confirm = Join-Path $PSScriptRoot '../../installer/Confirm-Signature.ps1'
        $unsigned = Join-Path $Folder 'unsigned.ps1'
        Set-Content -Path $unsigned -Value "'not signed'"
        Assert-Fails { & $confirm -Path $unsigned } 'is not signed' 'an unsigned file'

        # The running pwsh.exe has a signature that Windows trusts, with a timestamp.
        $signed = (Get-Process -Id $PID).Path
        $thumbprint = & $confirm -Path $signed -Trusted
        Assert-True ($thumbprint -match '^[0-9A-F]{40}$') 'Confirm-Signature.ps1 returns the certificate thumbprint'
        Assert-Equal $thumbprint (& $confirm -Path $signed -Thumbprint $thumbprint) 'a file signed with the expected certificate'
        Assert-Fails { & $confirm -Path $signed -Thumbprint ('0' * 40) } 'another certificate' 'a file signed with a different certificate'
    }
}
finally {
    Remove-Item $Folder -Recurse -Force
}

Write-Host ''
Write-Host "$script:Checks checks passed."
