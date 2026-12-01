<#
    The functions that .github/workflows/release.yml calls after it has built the six release files. They
    return the release file names, write the download list that goes above the release notes that GitHub
    generates, and write and check the update feed. release/tests/Test-Release.ps1 tests them.
#>

Set-StrictMode -Version Latest

# The highest file version that a 1.0.x release can have: its file version is 1.0.<build>.<revision>, and a
# field of a Windows file version is at most 65535.
$AboveEveryFirstVersion = [version] '1.0.65535.65535'

# Returns the six file names that installed copies request, given the file name of the package in the
# "download" URL of the update feed. An installed copy does not download that package. It derives the name
# of its own release file from it: it adds "-frameworkdependent" for a framework-dependent deployment, then
# "-userinstaller" for a per-user installation, or "-portable" with the extension .zip for a portable copy.
# The order is: self-contained per machine, per user and portable, then the three framework-dependent files.
#
# These names are a public contract: installed copies of 1.0.x and of this version request them. They are
# defined a second time in installer/Bravo.Installer.wixproj, which builds the files. release.yml fails when
# the build output differs from them, and Test-Release.ps1 pins them with the file names of 1.0.14.
function Get-RequestedFileName([string] $PackageName) {
    $name = [IO.Path]::GetFileNameWithoutExtension($PackageName)
    $extension = [IO.Path]::GetExtension($PackageName)
    foreach ($runtime in '', '-frameworkdependent') {
        "$name$runtime$extension"
        "$name$runtime-userinstaller$extension"
        "$name$runtime-portable.zip"
    }
}

# Returns the six file names of a release. The first is the self-contained per-machine package, which the
# update feed names; -Version is the semantic version of the build.
function Get-ReleaseFileName {
    [CmdletBinding()]
    param([Parameter(Mandatory)] [string] $Version)

    Get-RequestedFileName "Bravo.$Version.x64.msi"
}

function Get-ReleaseAddress([string] $Repository, [string] $Version, [string] $FileName) {
    "https://github.com/$Repository/releases/download/v$Version/$FileName"
}

# Returns the download list of a release as Markdown. release.yml passes it to "gh release create", which
# places it above the release notes that GitHub generates from the merged pull requests.
function New-ReleaseNotes {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [string] $Version,
        [Parameter(Mandatory)] [string] $Repository
    )

    # One entry for each file, in the order of Get-ReleaseFileName: the link text and the note after the link.
    $user = '_(installs without requiring admin rights, does not install Bravo as an External Tool)_'
    $portable = '_(unzip and run, does not install Bravo as an External Tool)_'
    $texts = @(
        @('Self contained', '**(RECOMMENDED)**'), @('Self contained - user', $user), @('Self contained - portable', $portable)
        @('Framework dependent', ''), @('Framework dependent - user', $user), @('Framework dependent - portable', $portable)
    )
    $names = @(Get-ReleaseFileName $Version)
    $links = for ($index = 0; $index -lt $names.Count; $index++) {
        "  - [$($texts[$index][0])]($(Get-ReleaseAddress $Repository $Version $names[$index])) $($texts[$index][1])".TrimEnd()
    }

    $runtime = 'https://dotnet.microsoft.com/download/dotnet/10.0'
    @(
        '## Download (64 bit)'
        '- Bravo self-contained'
        $links[0..2]
        ''
        "- Bravo framework-dependent - _smaller packages that do not include the .NET runtime: you need to [install separately]($runtime) the .NET Desktop Runtime and the ASP.NET Core Runtime, version 10_"
        $links[3..5]
        ''
    ) -join "`n"
}

# Writes currentversion.json, the update feed of a stable release, which installed copies of 1.0.x and of
# this version read to find a newer release.
#   version    the four-part file version of the release: an installed copy parses it as a System.Version
#              and compares it with its own file version
#   download   the URL of the self-contained per-machine package, from which an installed copy derives the
#              URL of its own release file (Get-RequestedFileName)
#   changelog  the URL of the releases page, which the application shows as a link
#   channel    always "Stable"; neither 1.0.x nor this version reads it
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
        download  = Get-ReleaseAddress $Repository $Version @(Get-ReleaseFileName $Version)[0]
        changelog = "https://github.com/$Repository/releases"
    }

    # UTF-8 without a byte order mark: 1.0.x reads the feed as the text of an HTTP response and parses that
    # string as JSON.
    $text = ($feed | ConvertTo-Json) -replace "`r`n", "`n"
    [IO.File]::WriteAllText($Path, "$text`n", [Text.UTF8Encoding]::new($false))
}

# Reads an update feed step by step as an installed 1.0.x does, and throws when 1.0.x would not report the
# release as newer, or would request a file that the release does not have. When the feed changes, change
# this function and its tests first, then the code of this version that reads the feed: ReleaseFeedDocument
# in src/Bravo.Platform.Windows/Updates and UpdateFile in src/Bravo.Core/Updates.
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
        # 1.0.x reads these three members, each as a string, and fails when one is missing.
        $feedVersion = $document.RootElement.GetProperty('version').GetString()
        $download = $document.RootElement.GetProperty('download').GetString()
        $changelog = $document.RootElement.GetProperty('changelog').GetString()
    }
    finally {
        $document.Dispose()
    }

    if ([version]::Parse($feedVersion) -le $AboveEveryFirstVersion) {
        throw "The version of the feed, $feedVersion, is not above every 1.0.x: an installed 1.0.x would not be told."
    }
    if (-not [uri]::IsWellFormedUriString($changelog, [UriKind]::Absolute)) {
        throw "The changelog of the feed is not an address: $changelog"
    }

    # 1.0.x requests its file at the "download" URL with another file name, so that URL must be the download
    # URL of a file of this release.
    $package = [IO.Path]::GetFileName([uri]::new($download, [UriKind]::Absolute).LocalPath)
    if ($download -cne (Get-ReleaseAddress $Repository $Version $package)) {
        throw "The download of the feed, $download, is not a file of the release $Version of $Repository."
    }
    foreach ($asked in Get-RequestedFileName $package) {
        if ($FileName -cnotcontains $asked) {
            throw "An installed 1.0.x would ask for $asked, which is not a file of the release."
        }
    }
}

Export-ModuleMember -Function Get-ReleaseFileName, New-ReleaseNotes, New-UpdateFeed, Confirm-UpdateFeed
