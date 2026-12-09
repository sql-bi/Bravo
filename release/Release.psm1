<#
    The functions that .github/workflows/release.yml uses to name the release files, create the download list for
    the release notes, and write and check the update feed. release/tests/Test-Release.ps1 tests them.
#>

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# Installed versions report a release as newer only if the feed version is higher than their own file version. Every
# 1.0 file version is lower than 1.1.0.0, so a feed version of at least 1.1.0.0 is higher than the file version of
# every installed 1.0 version.
$MinimumFeedVersion = [version] '1.1.0.0'

# Returns the six file names that installed versions request, given the file name in the "download" URL of the
# update feed. An installed version derives the name of its release file from that name by adding
# "-frameworkdependent" for a framework-dependent deployment, and then "-userinstaller" for a per-user installation,
# or "-portable" with the .zip extension for a portable copy. The names are in this order: self-contained per
# machine, per user, and portable, and then the same three for framework-dependent.
#
# Never change these names, because installed versions request them. ProductRelease.GetFileAddress in
# src/Bravo.Core/Updates derives the same names, and installer/Bravo.Installer.wixproj builds the files with them.
# release.yml fails if the build output has other names, and Test-Release.ps1 compares them with the file names of
# the 1.0.14 release.
function Get-RequestedFileName([string] $PackageName) {
    $name = [IO.Path]::GetFileNameWithoutExtension($PackageName)
    $extension = [IO.Path]::GetExtension($PackageName)
    foreach ($runtime in '', '-frameworkdependent') {
        "$name$runtime$extension"
        "$name$runtime-userinstaller$extension"
        "$name$runtime-portable.zip"
    }
}

# Returns the six release file names for a version, which is the semantic version of the build. The first is the
# self-contained per-machine package, which the update feed links to.
function Get-ReleaseFileName {
    [CmdletBinding()]
    param([Parameter(Mandatory)] [string] $Version)

    Get-RequestedFileName "Bravo.$Version.x64.msi"
}

# Returns the download URL of a release file.
function Get-ReleaseFileAddress([string] $Repository, [string] $Version, [string] $FileName) {
    "https://github.com/$Repository/releases/download/v$Version/$FileName"
}

# Returns the download list of a release as Markdown. release.yml passes it to "gh release create", which puts it
# above the release notes that GitHub generates from the merged pull requests.
function New-DownloadList {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [string] $Version,
        [Parameter(Mandatory)] [string] $Repository
    )

    # The link text and the note after the link for each file, in the order that Get-ReleaseFileName returns.
    $perUser = '_(installs without requiring admin rights, does not install Bravo as an External Tool)_'
    $portable = '_(unzip and run, does not install Bravo as an External Tool)_'
    $entries = @(
        @('Self contained', '**(RECOMMENDED)**'), @('Self contained - user', $perUser), @('Self contained - portable', $portable)
        @('Framework dependent', ''), @('Framework dependent - user', $perUser), @('Framework dependent - portable', $portable)
    )
    $names = @(Get-ReleaseFileName $Version)
    $links = for ($index = 0; $index -lt $names.Count; $index++) {
        $address = Get-ReleaseFileAddress $Repository $Version $names[$index]
        "  - [$($entries[$index][0])]($address) $($entries[$index][1])".TrimEnd()
    }

    $runtime = 'https://dotnet.microsoft.com/download/dotnet/10.0'
    @(
        '## Download (64 bit)'
        '- Bravo self-contained'
        $links[0..2]
        ''
        "- Bravo framework-dependent - _smaller packages without the .NET runtime. They need the .NET Desktop Runtime 10 and the ASP.NET Core Runtime 10, which you [install separately]($runtime)._"
        $links[3..5]
        ''
    ) -join "`n"
}

# Writes currentversion.json, the update feed of a stable release (docs/design/updates.md). Installed versions
# ignore its channel member, which is always "Stable".
function New-UpdateFeed {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [string] $Path,
        [Parameter(Mandatory)] [string] $Version,
        [Parameter(Mandatory)] [string] $FileVersion,
        [Parameter(Mandatory)] [string] $Repository
    )

    $feed = [ordered]@{
        channel   = 'Stable'
        version   = $FileVersion
        download  = Get-ReleaseFileAddress $Repository $Version @(Get-ReleaseFileName $Version)[0]
        changelog = "https://github.com/$Repository/releases"
    }

    # UTF-8 without a byte order mark, as RFC 8259 requires for JSON that is sent over a network. Installed versions
    # decode a response that has no charset and no byte order mark as UTF-8.
    $text = ($feed | ConvertTo-Json) -replace "`r`n", "`n"
    [IO.File]::WriteAllText($Path, "$text`n", [Text.UTF8Encoding]::new($false))
}

# Returns a string member of the update feed. Installed versions can't use a feed whose member is missing, null, or
# not a string.
function Get-FeedString([Text.Json.JsonElement] $Feed, [string] $Name) {
    $member = [Text.Json.JsonElement]::new()
    if (-not $Feed.TryGetProperty($Name, [ref] $member) -or $member.ValueKind -ne [Text.Json.JsonValueKind]::String) {
        throw "The update feed has no string member named '$Name'."
    }

    $member.GetString()
}

# Returns a URL member of the update feed. The application rejects the whole feed if one of its URLs isn't on a
# trusted site (ProductRelease), and New-UpdateFeed writes only https URLs on github.com.
function Get-FeedAddress([Text.Json.JsonElement] $Feed, [string] $Name) {
    $value = Get-FeedString $Feed $Name
    $address = $null
    if (-not [uri]::TryCreate($value, [UriKind]::Absolute, [ref] $address) -or $address.Scheme -cne 'https' -or
        $address.Host -cne 'github.com') {
        throw "The $Name URL in the update feed isn't an https URL on github.com: $value"
    }

    $address
}

# Reads an update feed as installed versions read it, and throws if they couldn't use it. ProductRelease in
# src/Bravo.Core/Updates reads the feed in the application, so this function must reject every feed that
# ProductRelease rejects.
function Confirm-UpdateFeed {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [string] $Path,
        [Parameter(Mandatory)] [string] $Version,
        [Parameter(Mandatory)] [string] $Repository,
        [Parameter(Mandatory)] [string[]] $FileName
    )

    $text = [Text.UTF8Encoding]::new($false, $true).GetString([IO.File]::ReadAllBytes($Path))
    $document = [Text.Json.JsonDocument]::Parse($text)
    try {
        $feed = $document.RootElement
        $feedVersion = Get-FeedString $feed 'version'
        $download = Get-FeedAddress $feed 'download'
        Get-FeedAddress $feed 'changelog' | Out-Null
    }
    finally {
        $document.Dispose()
    }

    # An installed version compares all four components of the version with its own file version. A version with
    # three components is lower than every build of that version, because System.Version gives the missing component
    # the value -1.
    if ($feedVersion -notmatch '^[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}$') {
        throw "The feed version, $feedVersion, doesn't have four numeric components."
    }
    if ([version] $feedVersion -lt $MinimumFeedVersion) {
        throw "The feed version, $feedVersion, is lower than $MinimumFeedVersion, so some installed 1.0 versions might not report the release as newer."
    }

    # An installed version replaces the file name in the "download" URL with the name of its release file. So the URL
    # must point into this release, and the release must have every file name that installed versions derive from it.
    $package = [IO.Path]::GetFileName($download.LocalPath)
    if ($download.OriginalString -cne (Get-ReleaseFileAddress $Repository $Version $package)) {
        throw "The download URL in the update feed isn't in release v$Version of ${Repository}: $($download.OriginalString)"
    }
    foreach ($requested in Get-RequestedFileName $package) {
        if ($FileName -cnotcontains $requested) {
            throw "Installed versions would request $requested, which isn't a file of release v$Version."
        }
    }
}

Export-ModuleMember -Function Get-ReleaseFileName, New-DownloadList, New-UpdateFeed, Confirm-UpdateFeed
