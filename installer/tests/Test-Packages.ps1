<#
.SYNOPSIS
    Installs, upgrades, and uninstalls the MSI packages on this computer, and checks the result of each step.

.DESCRIPTION
    The script changes the computer that it runs on. It installs and uninstalls Bravo, per machine and per user,
    writes to the application data directory, and turns telemetry off with a machine policy while it runs. So it
    runs only on a GitHub Actions runner.

    Every step is a silent installation, as a deployment tool runs it, with the installer's telemetry turned off.
    The Windows Installer log of each run is kept in the log folder.

.PARAMETER PackagesFolder
    The folder with the four packages under test.

.PARAMETER PreviousFolder
    The folder with three packages of 1.0.14: the two framework-dependent packages, per machine and per user, and
    the self-contained per-machine package.

.PARAMETER Version
    The semantic version of the packages under test, such as 1.1.0 or 1.1.0-beta.1. It's in their file names
    and in the main window title.

.PARAMETER FileVersion
    The application file version, which is the ProductVersion of the packages, such as 1.1.0.185.

.PARAMETER SignerThumbprint
    The thumbprint of the certificate that the build signed with. If it's set, the script checks that the
    installed host files have its signature.

.PARAMETER LogFolder
    The folder for the Windows Installer logs.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $PackagesFolder,
    [Parameter(Mandatory)] [string] $PreviousFolder,
    [Parameter(Mandatory)] [string] $Version,
    [Parameter(Mandatory)] [string] $FileVersion,
    [string] $SignerThumbprint = '',
    [Parameter(Mandatory)] [string] $LogFolder
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ($env:GITHUB_ACTIONS -ne 'true') {
    throw 'This script installs and uninstalls Bravo, so it runs only on a GitHub Actions runner.'
}

# The framework-dependent packages need the three .NET 10 runtimes. The runner image has them, and the script
# installs none of them.
$installedRuntimes = dotnet --list-runtimes
foreach ($runtime in 'Microsoft.NETCore.App', 'Microsoft.AspNetCore.App', 'Microsoft.WindowsDesktop.App') {
    if (-not ($installedRuntimes -match "^$runtime 10\.")) { throw "The runner has no $runtime 10." }
}

$UpgradeCode = '{888BDB48-B16A-4D9A-8FE6-0206897B1162}'
$RegistryKey = 'Software\SQLBI\Bravo'
$ChoiceNames = 'desktopShortcutEnabled', 'programMenuShortcutEnabled', 'installerTelemetryEnabled', 'applicationTelemetryEnabled'
$DataFolder = Join-Path $env:LOCALAPPDATA 'Bravo'
$ExternalToolFile = Join-Path ${env:CommonProgramFiles(x86)} 'Microsoft Shared\Power BI Desktop\External Tools\bravo.pbitool.json'

# The values that differ between the per-machine and the per-user installation contexts.
$Scopes = @{
    perMachine = @{
        Suffix        = ''
        ProductName   = 'Bravo for Power BI'
        RegistryRoot  = 'HKLM:'
        InstallFolder = Join-Path $env:ProgramFiles 'SQLBI\Bravo\'
        Desktop       = [Environment]::GetFolderPath('CommonDesktopDirectory')
        ProgramMenu   = [Environment]::GetFolderPath('CommonPrograms')
        Assignment    = '1'
    }
    perUser    = @{
        Suffix        = '-userinstaller'
        ProductName   = 'Bravo for Power BI (User)'
        RegistryRoot  = 'HKCU:'
        InstallFolder = Join-Path $env:LOCALAPPDATA 'Programs\SQLBI\Bravo\'
        Desktop       = [Environment]::GetFolderPath('DesktopDirectory')
        ProgramMenu   = [Environment]::GetFolderPath('Programs')
        Assignment    = '0'
    }
}

New-Item -ItemType Directory -Force $LogFolder | Out-Null

# Windows Installer is given full paths.
$PackagesFolder = (Resolve-Path $PackagesFolder).Path
$PreviousFolder = (Resolve-Path $PreviousFolder).Path
$LogFolder = (Resolve-Path $LogFolder).Path
$script:Checks = 0
$script:LogNumber = 0

# --- Checks -------------------------------------------------------------------------------------------------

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

function Write-Step([string] $Text) {
    Write-Host ''
    Write-Host "=== $Text"
}

# --- Windows Installer --------------------------------------------------------------------------------------

function Get-PackagePath([string] $Scope, [bool] $SelfContained, [string] $Folder = $PackagesFolder, [string] $PackageVersion = $Version) {
    $runtime = if ($SelfContained) { '' } else { '-frameworkdependent' }
    $path = Join-Path $Folder "Bravo.$PackageVersion.x64$runtime$($Scopes[$Scope].Suffix).msi"
    if (-not (Test-Path $path)) { throw "The package is missing: $path" }
    return $path
}

function Get-PreviousPackagePath([string] $Scope, [bool] $SelfContained = $false) {
    return Get-PackagePath $Scope $SelfContained $PreviousFolder '1.0.14'
}

# Runs msiexec.exe silently (/qn) and without a restart (/norestart), and returns its exit code. ExpectedFailure
# is the custom action that the test makes fail on purpose.
function Invoke-WindowsInstaller([string] $Arguments, [string] $Name, [string] $ExpectedFailure = '') {
    $script:LogNumber++
    $log = Join-Path $LogFolder ('{0:00}-{1}.log' -f $script:LogNumber, $Name)
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $process = Start-Process -FilePath 'msiexec.exe' -ArgumentList "$Arguments /qn /norestart /l*v `"$log`"" -Wait -PassThru
    Write-Host ("    msiexec {0} -> exit code {1} in {2:N0} s" -f $Arguments, $process.ExitCode, $watch.Elapsed.TotalSeconds)

    # The custom actions, in the order in which the log says that they were written to the installation
    # script. The log has no such line for the moment when a rollback custom action runs.
    $actions = @(Select-String -Path $log -Pattern 'Executing op: CustomActionSchedule\(Action=([^,]+),' |
        ForEach-Object { $_.Matches[0].Groups[1].Value })
    if ($actions.Count -gt 0) { Write-Host "    actions in the script: $($actions -join ', ')" }

    # A package ignores the result of its custom actions (Return="ignore"), so only the log shows a custom action
    # that failed.
    $failed = @(Select-String -Path $log -Pattern 'returned actual error code' | ForEach-Object { $_.Line })
    if ($ExpectedFailure -ne '') {
        $expected = "*CustomAction $ExpectedFailure returned actual error code*"
        Assert-True (@($failed -like $expected).Count -eq 1) "the custom action $ExpectedFailure failed once"
        $failed = @($failed -notlike $expected)
    }
    if ($failed.Count -gt 0) {
        throw "A custom action of the package failed:`n  $($failed -join "`n  ")"
    }

    return $process.ExitCode
}

# The packages are release builds, and their custom actions send the installer's telemetry events whenever
# INSTALLERTELEMETRYENABLED is 1, whatever the policies say. So every installation on the runner, and every
# uninstall of version 1.0.14, passes INSTALLERTELEMETRYENABLED=0.
$NoTelemetry = 'INSTALLERTELEMETRYENABLED=0'

function Install-Package([string] $Path, [string] $Name, [string] $Properties = '') {
    if ($Properties -notmatch 'INSTALLERTELEMETRYENABLED=') { $Properties = "$Properties $NoTelemetry".Trim() }
    $arguments = "/i `"$Path`" $Properties"
    return Invoke-WindowsInstaller $arguments $Name
}

function Uninstall-Product([string] $ProductCode, [string] $Name, [string] $Properties = '', [string] $ExpectedFailure = '') {
    $arguments = "/x $ProductCode $Properties".TrimEnd()
    return Invoke-WindowsInstaller $arguments $Name $ExpectedFailure
}

# Installs a package of 1.0.14 and returns its product, which is then the only installed product.
function Install-Previous([string] $Scope, [string] $Name, [string] $Properties = '', [bool] $SelfContained = $false) {
    $exitCode = Install-Package (Get-PreviousPackagePath $Scope $SelfContained) $Name $Properties
    Assert-Equal 0 $exitCode 'the exit code of the 1.0.14 installation'
    return (Get-Products)[0]
}

function Uninstall-Previous($Product, [string] $Name) {
    Assert-Equal 0 (Uninstall-Product $Product.Code $Name $NoTelemetry) 'the exit code of the 1.0.14 uninstall'
}

$script:Installer = New-Object -ComObject WindowsInstaller.Installer

function Get-InstallerProperty([string] $Name, [object[]] $Arguments) {
    return $script:Installer.GetType().InvokeMember($Name, 'GetProperty', $null, $script:Installer, $Arguments)
}

function Invoke-ComMethod($Object, [string] $Name, [object[]] $Arguments = @()) {
    return $Object.GetType().InvokeMember($Name, 'InvokeMethod', $null, $Object, $Arguments)
}

# Runs an SQL statement on a package database. For a SELECT statement, returns the first field of the first
# row, if there is one, as an integer, or as a string with -Text.
function Invoke-PackageStatement($Database, [string] $Sql, [switch] $Text) {
    $view = Invoke-ComMethod $Database 'OpenView' @($Sql)
    try {
        Invoke-ComMethod $view 'Execute' | Out-Null
        if ($Sql -notlike 'SELECT *') { return }
        $record = Invoke-ComMethod $view 'Fetch'
        if ($null -eq $record) { return }
        $field = if ($Text) { 'StringData' } else { 'IntegerData' }
        return $record.GetType().InvokeMember($field, 'GetProperty', $null, $record, @([int] 1))
    }
    finally {
        Invoke-ComMethod $view 'Close' | Out-Null
        [Runtime.InteropServices.Marshal]::FinalReleaseComObject($view) | Out-Null
    }
}

# Opens a package database and passes it to the script block. Mode 0 opens it read-only, and mode 1 in a
# transaction that the script block commits.
function Use-PackageDatabase([string] $Package, [int] $Mode, [scriptblock] $Use) {
    $database = Invoke-ComMethod $script:Installer 'OpenDatabase' @([string] $Package, $Mode)
    try {
        & $Use $database
    }
    finally {
        # Windows Installer can open the package file only after this process has released it.
        [Runtime.InteropServices.Marshal]::FinalReleaseComObject($database) | Out-Null
        [GC]::Collect()
        [GC]::WaitForPendingFinalizers()
    }
}

# Runs a SELECT statement on a package database and returns one array with every row, each row an array of
# its fields as strings. Assign the result to a variable before a foreach loop, because a loop over the call itself
# gets the whole array as one item.
function Get-PackageRows($Database, [string] $Sql) {
    $view = Invoke-ComMethod $Database 'OpenView' @($Sql)
    try {
        Invoke-ComMethod $view 'Execute' | Out-Null
        $rows = [Collections.Generic.List[object]]::new()
        while ($null -ne ($record = Invoke-ComMethod $view 'Fetch')) {
            $count = $record.GetType().InvokeMember('FieldCount', 'GetProperty', $null, $record, $null)
            $rows.Add(@(foreach ($index in 1..$count) { $record.GetType().InvokeMember('StringData', 'GetProperty', $null, $record, @([int] $index)) }))
            [Runtime.InteropServices.Marshal]::FinalReleaseComObject($record) | Out-Null
        }
        return , $rows.ToArray()
    }
    finally {
        Invoke-ComMethod $view 'Close' | Out-Null
        [Runtime.InteropServices.Marshal]::FinalReleaseComObject($view) | Out-Null
    }
}

# Returns the files that a package installs as sorted lines "<path in the installation folder> <size>", one for each
# row of its File table, with the directory resolved through the Directory table up to INSTALLFOLDER. The result is
# cached for each package, because the table doesn't change.
$PackageFiles = @{}

function Get-PackageFiles([string] $Package) {
    if (-not $PackageFiles.ContainsKey($Package)) {
        $files = Use-PackageDatabase $Package 0 {
            param($database)
            $parents = @{}
            $names = @{}
            $directoryRows = Get-PackageRows $database 'SELECT `Directory`, `Directory_Parent`, `DefaultDir` FROM `Directory`'
            foreach ($row in $directoryRows) {
                $parents[$row[0]] = $row[1]
                # DefaultDir is "target:source", and each name is "short|long" or a long name alone.
                $names[$row[0]] = (($row[2] -split ':')[0] -split '\|')[-1]
            }
            $fileRows = Get-PackageRows $database 'SELECT `File`.`FileName`, `File`.`FileSize`, `Component`.`Directory_` FROM `File`, `Component` WHERE `File`.`Component_` = `Component`.`Component`'
            foreach ($row in $fileRows) {
                $path = ($row[0] -split '\|')[-1]
                for ($directory = $row[2]; $directory -ne 'INSTALLFOLDER'; $directory = $parents[$directory]) {
                    if (-not $parents.ContainsKey($directory)) { throw "The file $path of the package isn't in INSTALLFOLDER." }
                    $path = Join-Path $names[$directory] $path
                }
                "$path $($row[1])"
            }
        }
        $PackageFiles[$Package] = @($files | Sort-Object)
    }
    return $PackageFiles[$Package]
}

# The custom action that the test adds to a copy of a package, and the property that enables it.
$FailingAction = 'FailRemoval'
$FailRemoval = 'FAILREMOVAL=1'

# Returns a copy of a package that the script block has changed. The block gets the database of the copy. A test
# changes a copy, so no package that the build produces contains what only a test needs.
function New-ChangedPackage([string] $Package, [string] $Name, [scriptblock] $Change) {
    $copy = Join-Path ([IO.Path]::GetTempPath()) "$Name-$([IO.Path]::GetFileName($Package))"
    Copy-Item $Package $copy -Force

    Use-PackageDatabase $copy 1 {
        param($database)
        & $Change $database
        Invoke-ComMethod $database 'Commit' | Out-Null
    }
    return $copy
}

# Returns a copy of a package whose uninstall fails when FAILREMOVAL=1 is on its command line. The copy has a
# deferred custom action that runs a program that exits with an error. The action is sequenced right after
# RemoveFiles, so it runs after the files and the registration are removed, and before the custom actions at the
# end of the installation script, which can't be rolled back.
function New-PackageWithFailingRemoval([string] $Package) {
    return New-ChangedPackage $Package 'failing-removal' {
        param($database)
        $removeFiles = Invoke-PackageStatement $database 'SELECT `Sequence` FROM `InstallExecuteSequence` WHERE `Action` = ''RemoveFiles'''
        $taken = Invoke-PackageStatement $database ('SELECT `Sequence` FROM `InstallExecuteSequence` WHERE `Sequence` = {0}' -f ($removeFiles + 1))
        Assert-True ($null -eq $taken) 'no action of the package has the sequence number after RemoveFiles'

        # Type 1074 is 50, an executable whose path is a property value, plus 1024, deferred. It runs as the user
        # who uninstalls, and its exit code isn't ignored.
        Invoke-PackageStatement $database ('INSERT INTO `Property` (`Property`, `Value`) VALUES (''FailRemovalProgram'', ''{0}'')' -f $env:ComSpec)
        Invoke-PackageStatement $database ('INSERT INTO `CustomAction` (`Action`, `Type`, `Source`, `Target`) VALUES (''{0}'', 1074, ''FailRemovalProgram'', ''/c exit 1'')' -f $FailingAction)
        Invoke-PackageStatement $database ('INSERT INTO `InstallExecuteSequence` (`Action`, `Condition`, `Sequence`) VALUES (''{0}'', ''REMOVE="ALL" AND FAILREMOVAL="1"'', {1})' -f $FailingAction, ($removeFiles + 1))
    }
}

function New-PackageCode {
    return "{$([guid]::NewGuid().ToString().ToUpperInvariant())}"
}

# Returns a copy of a package as another build of the same commit would produce it, with the same version and files
# but a new ProductCode and package code, which every build generates.
function New-OtherBuild([string] $Package) {
    return New-ChangedPackage $Package 'other-build' {
        param($database)
        Invoke-PackageStatement $database ('UPDATE `Property` SET `Value` = ''{0}'' WHERE `Property` = ''ProductCode''' -f (New-PackageCode))

        # Property 9 of the summary information is the revision number, which holds the package code. The
        # argument 1 is the number of properties that change.
        $summary = $database.GetType().InvokeMember('SummaryInformation', 'GetProperty', $null, $database, @([int] 1))
        try {
            $summary.GetType().InvokeMember('Property', 'SetProperty', $null, $summary, @([int] 9, [string] (New-PackageCode))) | Out-Null
            Invoke-ComMethod $summary 'Persist' | Out-Null
        }
        finally {
            [Runtime.InteropServices.Marshal]::FinalReleaseComObject($summary) | Out-Null
        }
    }
}

# Returns the installed products with the UpgradeCode, in both installation contexts.
function Get-Products {
    $products = @()
    foreach ($code in @(Get-InstallerProperty 'RelatedProducts' @($UpgradeCode))) {
        # InstalledProductName and VersionString are the values that Windows Installer registered for the
        # installed product. Windows shows the same values in Installed apps.
        $product = [pscustomobject]@{
            Code          = $code
            Name          = Get-InstallerProperty 'ProductInfo' @($code, 'ProductName')
            InstalledName = Get-InstallerProperty 'ProductInfo' @($code, 'InstalledProductName')
            Version       = Get-InstallerProperty 'ProductInfo' @($code, 'VersionString')
            Assignment    = Get-InstallerProperty 'ProductInfo' @($code, 'AssignmentType')
        }
        Write-Host "    installed: $($product.Name) $($product.Version) $($product.Code) assignment=$($product.Assignment)"
        $products += $product
    }
    return , $products
}

function Assert-NoProduct {
    $products = Get-Products
    Assert-Equal 0 $products.Count 'the number of installed products'
}

function Assert-SingleProduct([string] $Scope) {
    $products = Get-Products
    Assert-Equal 1 $products.Count 'the number of installed products'
    Assert-Equal $Scopes[$Scope].ProductName $products[0].Name 'the product name'
    Assert-Equal $Scopes[$Scope].ProductName $products[0].InstalledName 'the name in Installed apps'
    Assert-Equal $FileVersion $products[0].Version 'the product version, which Installed apps shows'
    Assert-Equal $Scopes[$Scope].Assignment $products[0].Assignment 'the installation context (1 is per machine)'
    return $products[0]
}

# --- What an installation leaves ----------------------------------------------------------------------------

function Get-RegistryValue([string] $Scope, [string] $Name) {
    $key = Join-Path $Scopes[$Scope].RegistryRoot $RegistryKey
    $item = Get-ItemProperty -Path $key -Name $Name -ErrorAction SilentlyContinue
    if ($null -eq $item) { return $null }
    return $item.$Name
}

function Get-Choices([string] $Scope) {
    $choices = [ordered]@{}
    foreach ($name in $ChoiceNames) { $choices[$name] = Get-RegistryValue $Scope $name }
    return $choices
}

function Format-Choices($Choices) {
    return ($Choices.Keys | ForEach-Object { "$_='$($Choices[$_])'" }) -join ' '
}

# Returns the four choices as a package writes them to the registry, in the order of $ChoiceNames: '1' for each
# name in $On, an empty string for the others.
function New-Choices([string[]] $On) {
    $choices = [ordered]@{}
    foreach ($name in $ChoiceNames) { $choices[$name] = if ($On -contains $name) { '1' } else { '' } }
    return $choices
}

function Get-ShortcutTarget([string] $Folder, [string] $Scope) {
    $path = Join-Path $Folder "$($Scopes[$Scope].ProductName).lnk"
    if (-not (Test-Path $path)) { return $null }
    return (New-Object -ComObject WScript.Shell).CreateShortcut($path).TargetPath
}

function Read-ExternalTool {
    if (-not (Test-Path $ExternalToolFile)) { return $null }
    return Get-Content $ExternalToolFile -Raw | ConvertFrom-Json
}

# Returns the files in the installation folder, in the format of Get-PackageFiles.
function Get-InstalledFiles([string] $InstallFolder) {
    return @(Get-ChildItem -LiteralPath $InstallFolder -File -Recurse -Force |
        ForEach-Object { "$([IO.Path]::GetRelativePath($InstallFolder, $_.FullName)) $($_.Length)" } | Sort-Object)
}

# Checks that the installation folder has exactly the package files, each with its size. After an upgrade,
# this finds a file that Windows Installer skipped, and a file that the earlier version left.
function Assert-PackageFilesInstalled([string] $Package, [string] $InstallFolder) {
    $expected = Get-PackageFiles $Package
    $differences = @(Compare-Object $expected (Get-InstalledFiles $InstallFolder) | ForEach-Object {
            $kind = if ($_.SideIndicator -eq '<=') { 'missing' } else { 'not in the package' }
            "`n      $kind`: $($_.InputObject)"
        })
    Assert-True ($differences.Count -eq 0) "the $($expected.Count) files of the package are installed, with their sizes$($differences -join '')"
}

# Returns the type of a registry value, such as String for REG_SZ, or $null if the value doesn't exist.
function Get-RegistryValueKind([string] $Scope, [string] $Name) {
    $key = Get-Item -Path (Join-Path $Scopes[$Scope].RegistryRoot $RegistryKey)
    try {
        if ($key.GetValueNames() -notcontains $Name) { return $null }
        return $key.GetValueKind($Name).ToString()
    }
    finally {
        $key.Dispose()
    }
}

# Checks everything that a package installs for the given choices, and returns the installed product.
function Assert-Installed([string] $Scope, [string] $InstallFolder, $ExpectedChoices, [bool] $SelfContained) {
    $product = Assert-SingleProduct $Scope
    $executable = Join-Path $InstallFolder 'Bravo.exe'

    Assert-Equal $FileVersion (Get-Item $executable).VersionInfo.FileVersion 'the file version of Bravo.exe'
    if ($SignerThumbprint -ne '') {
        # The package must contain the host files that this build signed, not files of an earlier build.
        $hostFiles = @($executable) + @((Get-ChildItem -Path $InstallFolder -Filter 'Bravo*.dll').FullName)
        & (Join-Path $PSScriptRoot '..\Confirm-Signature.ps1') -Path $hostFiles -Thumbprint $SignerThumbprint | Out-Null
        Assert-True $true "the $($hostFiles.Count) installed host files have the signature of the build"
    }
    Assert-PackageFilesInstalled (Get-PackagePath $Scope $SelfContained) $InstallFolder

    Assert-Equal $InstallFolder (Get-RegistryValue $Scope 'installFolder') 'the registry value installFolder'
    Assert-Equal (Format-Choices $ExpectedChoices) (Format-Choices (Get-Choices $Scope)) 'the choices in the registry'
    # The application reads installFolder and applicationTelemetryEnabled only as REG_SZ values, and it takes a
    # missing applicationTelemetryEnabled as no choice (RegistryInstallationReader). So every value must exist, and
    # a choice that is off must be an empty string. The next upgrade or uninstall reads the four choices back.
    foreach ($name in @('installFolder') + $ChoiceNames) {
        Assert-Equal 'String' (Get-RegistryValueKind $Scope $name) "the type of the registry value $name (String is REG_SZ)"
    }

    $desktopTarget = if ($ExpectedChoices.desktopShortcutEnabled -eq '1') { $executable } else { $null }
    $programMenuTarget = if ($ExpectedChoices.programMenuShortcutEnabled -eq '1') { $executable } else { $null }
    Assert-Equal $desktopTarget (Get-ShortcutTarget $Scopes[$Scope].Desktop $Scope) 'the target of the desktop shortcut'
    Assert-Equal $programMenuTarget (Get-ShortcutTarget $Scopes[$Scope].ProgramMenu $Scope) 'the target of the Start menu shortcut'

    $tool = Read-ExternalTool
    if ($Scope -eq 'perMachine') {
        Assert-True ($null -ne $tool) 'the external tool is registered'
        Assert-Equal $executable $tool.path 'the executable that the external tool registration starts'
        Assert-Equal 'Bravo' $tool.name 'the name of the external tool'
        Assert-Equal '--server="%server%" --database="%database%"' $tool.arguments 'the arguments of the external tool'
    }
    else {
        Assert-True ($null -eq $tool) 'no external tool is registered'
    }

    return $product
}

function Assert-Removed([string] $Scope, [string] $InstallFolder) {
    Assert-NoProduct
    Assert-True (-not (Test-Path $InstallFolder)) "the folder $InstallFolder is removed"
    Assert-True ($null -eq (Get-RegistryValue $Scope 'installFolder')) 'the registry value installFolder is removed'
    Assert-True ($null -eq (Get-ShortcutTarget $Scopes[$Scope].Desktop $Scope)) 'the desktop shortcut is removed'
    Assert-True ($null -eq (Get-ShortcutTarget $Scopes[$Scope].ProgramMenu $Scope)) 'the Start menu shortcut is removed'
    Assert-True (-not (Test-Path $ExternalToolFile)) 'the external tool registration is removed'
}

# --- The user's data ---------------------------------------------------------------------------------------

$UserDataFiles = [ordered]@{
    'usersettings.json' = '{ "marker": "settings of the test" }'
    'any-file.txt'      = 'a file of the test'
}

function Write-UserData {
    New-Item -ItemType Directory -Force $DataFolder | Out-Null
    foreach ($name in $UserDataFiles.Keys) { Set-Content -Path (Join-Path $DataFolder $name) -Value $UserDataFiles[$name] }
}

# Returns whether the test files in the data directory are unchanged. A file that was emptied reads as $null and
# counts as changed.
function Test-UserData {
    foreach ($name in $UserDataFiles.Keys) {
        $path = Join-Path $DataFolder $name
        if (-not (Test-Path $path)) { return $false }
        $text = Get-Content $path -Raw
        if ($null -eq $text -or $text.Trim() -cne $UserDataFiles[$name]) { return $false }
    }
    return $true
}

function Remove-UserData {
    if (Test-Path $DataFolder) { Remove-Item $DataFolder -Recurse -Force }
}

# The registry value that hides the version in the main window title. No package writes it, and an uninstall
# doesn't delete it.
$TitleKey = Join-Path 'HKCU:' $RegistryKey
$TitleVersionHiddenName = 'applicationTitleVersionHidden'

function Set-TitleVersionHidden {
    if (-not (Test-Path $TitleKey)) { New-Item -Path $TitleKey -Force | Out-Null }
    New-ItemProperty -Path $TitleKey -Name $TitleVersionHiddenName -PropertyType DWord -Value 1 -Force | Out-Null
}

function Remove-TitleVersionHidden {
    Remove-ItemProperty -Path $TitleKey -Name $TitleVersionHiddenName -ErrorAction SilentlyContinue
}

# --- The application ----------------------------------------------------------------------------------------

function Start-Application([string] $InstallFolder) {
    $process = Start-Process -FilePath (Join-Path $InstallFolder 'Bravo.exe') -PassThru
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while ($process.MainWindowHandle -eq [IntPtr]::Zero) {
        if ($process.HasExited) { throw "Bravo exited with code $($process.ExitCode) before it showed its window." }
        if ($watch.Elapsed.TotalSeconds -gt 60) { $process.Kill(); throw "Bravo didn't show its window within 60 seconds." }
        Start-Sleep -Milliseconds 200
        $process.Refresh()
    }
    return $process
}

# The WebView2 browser processes keep files in the data directory open for a short time after the application
# has exited, so wait until they exit.
function Wait-WebViewEnd {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while ($watch.Elapsed.TotalSeconds -lt 30) {
        $left = @(Get-CimInstance Win32_Process -Filter "Name = 'msedgewebview2.exe'" | Where-Object { $_.CommandLine -like "*$DataFolder*" })
        if ($left.Count -eq 0) { return }
        Start-Sleep -Milliseconds 500
    }
    throw "The WebView2 processes didn't exit within 30 seconds."
}

# Starts the installed application, checks that it's a release build and which .NET runtime it runs on, and
# closes its main window.
function Assert-ApplicationRuns([string] $InstallFolder, [bool] $SelfContained, [string] $Title = "Bravo for Power BI - v$Version") {
    $process = Start-Application $InstallFolder
    try {
        Assert-Equal $Title $process.MainWindowTitle 'the window title of a release build'
        $runtime = ($process.Modules | Where-Object { $_.ModuleName -eq 'coreclr.dll' }).FileName
        $carried = $runtime.StartsWith($InstallFolder, [StringComparison]::OrdinalIgnoreCase)
        Assert-Equal $SelfContained $carried "the .NET runtime is the one in the installation folder ($runtime)"
        $process.CloseMainWindow() | Out-Null
    }
    catch {
        if (-not $process.HasExited) { $process.Kill() }
        throw
    }
    Assert-ApplicationEnds $process 'the application exits when its window is closed'
    $log = Get-ChildItem (Join-Path $DataFolder 'Logs') -Filter '*.log' | Sort-Object LastWriteTimeUtc | Select-Object -Last 1
    # The application writes this line only if the build has the telemetry connection string, so the check also shows
    # that the installed Bravo.dll has it.
    Assert-True ($null -ne $log -and (Select-String -Path $log.FullName -Pattern 'Telemetry is disabled. Set by policy: True.' -SimpleMatch -Quiet)) 'the log of the run says that the policy turned telemetry off'
}

# Checks that the application exits by itself with the expected exit code, 0 by default, and waits until its
# WebView2 processes have exited.
function Assert-ApplicationEnds($Process, [string] $What, [int] $ExitCode = 0) {
    try {
        Assert-True ($Process.WaitForExit(15000)) $What
        Assert-Equal $ExitCode $Process.ExitCode 'the exit code of the application'
    }
    finally {
        if (-not $Process.HasExited) { $Process.Kill() }
    }
    Wait-WebViewEnd
    Assert-True (-not (Test-Path (Join-Path $DataFolder 'Telemetry'))) 'the application stored no telemetry to send later'
}

# The application's machine policy key. The runner doesn't have it, so the script creates it when it starts and
# deletes it when it ends.
$PolicyVendorKey = 'SOFTWARE\Policies\SQLBI'
$PolicyKey = 'SOFTWARE\Policies\SQLBI\Bravo\OptionSettings'
$TelemetryPolicyName = 'TelemetryEnabled'

# The TelemetryEnabled machine policy turns the application's telemetry off for the whole run. The custom actions
# don't read it, so the installations pass $NoTelemetry instead.
function Set-TelemetryForbidden {
    Assert-True ($null -eq [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey($PolicyVendorKey)) 'the runner has no SQLBI policy key'
    $key = [Microsoft.Win32.Registry]::LocalMachine.CreateSubKey($PolicyKey)
    try {
        $key.SetValue($TelemetryPolicyName, 0, [Microsoft.Win32.RegistryValueKind]::DWord)
    }
    finally {
        $key.Dispose()
    }
    Assert-TelemetryForbidden
}

function Assert-TelemetryForbidden {
    $value = [Microsoft.Win32.Registry]::GetValue("HKEY_LOCAL_MACHINE\$PolicyKey", $TelemetryPolicyName, $null)
    Assert-Equal 0 $value 'the machine policy that turns telemetry off'
}

function Remove-Policies {
    [Microsoft.Win32.Registry]::LocalMachine.DeleteSubKeyTree($PolicyVendorKey, $false)
}

function New-PolicyDenyRule {
    $user = [Security.Principal.WindowsIdentity]::GetCurrent().User
    return [Security.AccessControl.RegistryAccessRule]::new($user, [Security.AccessControl.RegistryRights]::QueryValues, [Security.AccessControl.AccessControlType]::Deny)
}

# The key is opened with only the ReadPermissions and ChangePermissions rights, because the deny rule blocks read
# access.
function Set-PolicyDenyRule([bool] $Denied) {
    $rights = [Security.AccessControl.RegistryRights] 'ReadPermissions, ChangePermissions'
    $key = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey($PolicyKey, [Microsoft.Win32.RegistryKeyPermissionCheck]::ReadWriteSubTree, $rights)
    try {
        $security = $key.GetAccessControl()
        if ($Denied) { $security.AddAccessRule((New-PolicyDenyRule)) } else { $security.RemoveAccessRuleSpecific((New-PolicyDenyRule)) }
        $key.SetAccessControl($security)
    }
    finally {
        $key.Dispose()
    }
}

# Denies the application read access to the machine policy key, as an administrator might by mistake. The installed
# application then shows a message box and exits with code 5, without showing its main window.
function Assert-UnreadablePoliciesPreventStartup([string] $InstallFolder) {
    Assert-TelemetryForbidden
    try {
        Set-PolicyDenyRule $true
        $process = Start-Application $InstallFolder
        try {
            Assert-Equal 'Bravo for Power BI' $process.MainWindowTitle "the title of the message that says the policies can't be read"
            $process.CloseMainWindow() | Out-Null
        }
        catch {
            if (-not $process.HasExited) { $process.Kill() }
            throw
        }
        Assert-ApplicationEnds $process 'the application exits when its message is closed' 5
    }
    finally {
        Set-PolicyDenyRule $false
    }
    Assert-TelemetryForbidden
}

# --- Scenarios ----------------------------------------------------------------------------------------------

# The choices that every installation in this script makes, which are the defaults of a first installation with the
# installer's telemetry turned off.
$DefaultChoices = New-Choices 'desktopShortcutEnabled', 'programMenuShortcutEnabled', 'applicationTelemetryEnabled'

# A user who installs without properties finds the installer telemetry check box selected. The installations of
# this script turn it off, so this test reads the default from the package tables.
function Test-InstallerTelemetryDefault {
    Write-Step "The installer's telemetry is on in a first installation without properties"
    $action = 'DefaultINSTALLERTELEMETRYENABLED'
    foreach ($scope in 'perMachine', 'perUser') {
        foreach ($selfContained in $false, $true) {
            $package = Get-PackagePath $scope $selfContained
            $name = [IO.Path]::GetFileName($package)
            Use-PackageDatabase $package 0 {
                param($database)
                $property = Invoke-PackageStatement $database "SELECT ``Source`` FROM ``CustomAction`` WHERE ``Action`` = '$action'" -Text
                $value = Invoke-PackageStatement $database "SELECT ``Target`` FROM ``CustomAction`` WHERE ``Action`` = '$action'" -Text
                Assert-Equal 'INSTALLERTELEMETRYENABLED=1' "$property=$value" "what $action of $name sets"
                foreach ($sequence in 'InstallUISequence', 'InstallExecuteSequence') {
                    $condition = Invoke-PackageStatement $database "SELECT ``Condition`` FROM ``$sequence`` WHERE ``Action`` = '$action'" -Text
                    Assert-True ($condition -like 'NOT INSTALLERTELEMETRYENABLED AND ((NOT Installed AND NOT WIX_UPGRADE_DETECTED) OR *') "$action of $name runs in $sequence for a first installation with no value ($condition)"
                }
            }
        }
    }
}

# The staged folder decides what a package installs, so these checks read the File table of each package once.
# Assert-Installed then checks that an installation has exactly the files of its package.
function Test-PackageContents {
    Write-Step 'The packages contain the application and nothing that only the build needs'
    foreach ($scope in 'perMachine', 'perUser') {
        foreach ($selfContained in $false, $true) {
            $package = Get-PackagePath $scope $selfContained
            $name = [IO.Path]::GetFileName($package)
            $paths = @(Get-PackageFiles $package | ForEach-Object { $_.Substring(0, $_.LastIndexOf(' ')) })
            $required = 'Bravo.exe', 'Bravo.dll', 'WebView2Loader.dll', 'wwwroot\index.html', 'wwwroot\js\main.js', 'wwwroot\css\main.css',
                'policies\bravo.admx', 'policies\sqlbi.admx', 'policies\en-US\bravo.adml', 'policies\en-US\sqlbi.adml'
            foreach ($file in $required) {
                Assert-True ($paths -contains $file) "$name contains $file"
            }
            foreach ($entry in 'Bravo.Setup.CA.dll', 'Bravo.Setup.dll', 'Bravo.xml', 'runtimes', 'it') {
                $found = @($paths | Where-Object { $_ -eq $entry -or $_.StartsWith("$entry\") })
                Assert-True ($found.Count -eq 0) "$name doesn't contain $entry"
            }
            Assert-Equal $selfContained ($paths -contains 'coreclr.dll') "$name includes the .NET runtime"
        }
    }
}

# RemoveUserData can't be rolled back, so it's the last action of the installation script, and no later action
# can fail an uninstall that has already deleted the user's data.
function Test-DataRemovalIsTheLastStep {
    Write-Step "Deleting the user's data is the last step of the script"
    foreach ($scope in 'perMachine', 'perUser') {
        foreach ($selfContained in $false, $true) {
            $package = Get-PackagePath $scope $selfContained
            $name = [IO.Path]::GetFileName($package)
            Use-PackageDatabase $package 0 {
                param($database)
                $removal = Invoke-PackageStatement $database 'SELECT `Sequence` FROM `InstallExecuteSequence` WHERE `Action` = ''RemoveUserData'''
                $end = Invoke-PackageStatement $database 'SELECT `Sequence` FROM `InstallExecuteSequence` WHERE `Action` = ''InstallFinalize'''
                Assert-True ($null -ne $removal -and $removal -lt $end) "RemoveUserData of $name is in the script, before its end"
                $after = Invoke-PackageStatement $database ('SELECT `Action` FROM `InstallExecuteSequence` WHERE `Sequence` > {0} AND `Sequence` < {1}' -f $removal, $end) -Text
                Assert-True ($null -eq $after) "no action of $name is between RemoveUserData and the end of the script ($after)"
            }
        }
    }
}

# A first installation, a run of the application, an upgrade while the application runs, and the uninstall.
function Test-InstallUpgradeRemove([string] $Scope) {
    $folder = $Scopes[$Scope].InstallFolder

    Write-Step "$Scope`: a first installation"
    Remove-UserData
    Assert-NoProduct
    Assert-Equal 0 (Install-Package (Get-PackagePath $Scope $false) "$Scope-install") 'the exit code of the installation'
    $first = Assert-Installed $Scope $folder $DefaultChoices $false

    Write-Step "$Scope`: the installed application starts and exits"
    Assert-ApplicationRuns $folder $false

    Write-Step "$Scope`: the installed application doesn't start with policies that it can't read"
    Assert-UnreadablePoliciesPreventStartup $folder

    # The other build has the version of the installed one. Windows Installer compares only the first three
    # fields of the ProductVersion, and the package replaces a product of the same version, as a release replaces a
    # preview of the same version.
    Write-Step "$Scope`: another build of this version is installed while the application runs"
    Write-UserData
    $other = New-OtherBuild (Get-PackagePath $Scope $false)
    $running = Start-Application $folder
    try {
        $exitCode = Install-Package $other "$Scope-upgrade-while-running"
        Assert-Equal 0 $exitCode 'the exit code of the upgrade, which requires no restart'
    }
    catch {
        if (-not $running.HasExited) { $running.Kill() }
        throw
    }
    Remove-Item $other
    Assert-ApplicationEnds $running 'the running application was closed'
    Assert-True (@(Get-Process Bravo -ErrorAction SilentlyContinue).Count -eq 0) "the application isn't started again"
    $product = Assert-Installed $Scope $folder $DefaultChoices $false
    Assert-True ($product.Code -ne $first.Code) 'the other build, which is another product, replaced the first one'
    Assert-True (Test-UserData) "the user's data is unchanged"

    Write-Step "$Scope`: the uninstall"
    Assert-Equal 0 (Uninstall-Product $product.Code "$Scope-remove") 'the exit code of the uninstall'
    Assert-Removed $Scope $folder
    Assert-True (-not (Test-Path $DataFolder)) 'the uninstall deletes the data directory of the user who uninstalls, as the 1.0.14 uninstall does'
}

# The public properties on the command line. The same command line gives version 1.0.14 and this version the same
# choices, shortcuts, and installation folder.
function Test-PublicProperties {
    $folder = 'C:\Bravo Custom\'
    $properties = "INSTALLFOLDER=`"$($folder.TrimEnd('\'))`" DESKTOPSHORTCUTENABLED=0 PROGRAMMENUSHORTCUTENABLED=1 $NoTelemetry APPLICATIONTELEMETRYENABLED=no TELEMETRYUSERID=someone"
    $expected = New-Choices 'programMenuShortcutEnabled'

    Write-Step 'perMachine: the public properties, passed to 1.0.14'
    $previous = Install-Previous 'perMachine' 'properties-1.0.14-install' $properties
    $previousChoices = Format-Choices (Get-Choices 'perMachine')
    $previousFolder = Get-RegistryValue 'perMachine' 'installFolder'
    $previousDesktop = $null -ne (Get-ShortcutTarget $Scopes.perMachine.Desktop 'perMachine')
    $previousProgramMenu = $null -ne (Get-ShortcutTarget $Scopes.perMachine.ProgramMenu 'perMachine')
    Write-Host "    1.0.14: folder='$previousFolder' $previousChoices desktop=$previousDesktop programMenu=$previousProgramMenu"
    Uninstall-Previous $previous 'properties-1.0.14-remove'
    Assert-NoProduct

    Write-Step 'perMachine: the same public properties, passed to this version'
    Assert-Equal 0 (Install-Package (Get-PackagePath 'perMachine' $false) 'properties-install' $properties) 'the exit code of the installation'
    $product = Assert-Installed 'perMachine' $folder $expected $false
    Assert-Equal $previousChoices (Format-Choices (Get-Choices 'perMachine')) 'the choices, as 1.0.14 wrote them'
    Assert-Equal $previousFolder (Get-RegistryValue 'perMachine' 'installFolder') 'the installation folder, as 1.0.14 wrote it'
    Assert-Equal $previousDesktop ($null -ne (Get-ShortcutTarget $Scopes.perMachine.Desktop 'perMachine')) 'a desktop shortcut, as with 1.0.14'
    Assert-Equal $previousProgramMenu ($null -ne (Get-ShortcutTarget $Scopes.perMachine.ProgramMenu 'perMachine')) 'a Start menu shortcut, as with 1.0.14'

    Assert-Equal 0 (Uninstall-Product $product.Code 'properties-remove') 'the exit code of the uninstall'
    Assert-Removed 'perMachine' $folder
}

# Installs 1.0.14 with the given choices, writes user data, and hides the version in the window title, then installs
# this version over it with the package of the same deployment.
function Test-UpgradeFromPrevious([string] $Scope, [bool] $SelfContained, [string] $Properties, $ExpectedChoices) {
    $folder = $Scopes[$Scope].InstallFolder
    $deployment = if ($SelfContained) { 'selfcontained' } else { 'frameworkdependent' }
    $choices = if ($Properties -ne '') { $Properties } else { 'the default choices' }

    Write-Step "$Scope $deployment`: 1.0.14 is installed with $choices"
    Remove-UserData
    $previous = Install-Previous $Scope "$Scope-$deployment-1.0.14-install" $Properties $SelfContained
    Assert-Equal $folder (Get-RegistryValue $Scope 'installFolder') 'the installation folder of 1.0.14'
    $previousChoices = Format-Choices (Get-Choices $Scope)
    Write-Host "    1.0.14: $previousChoices"
    Write-UserData
    Set-TitleVersionHidden

    Write-Step "$Scope $deployment`: this version is installed over 1.0.14"
    Assert-Equal 0 (Install-Package (Get-PackagePath $Scope $SelfContained) "$Scope-$deployment-upgrade-from-1.0.14") 'the exit code of the upgrade'
    $product = Assert-Installed $Scope $folder $ExpectedChoices $SelfContained
    Assert-True ($product.Code -ne $previous.Code) '1.0.14 is no longer installed'
    Assert-Equal $previousChoices (Format-Choices (Get-Choices $Scope)) 'the choices, as 1.0.14 wrote them'
    Assert-True (Test-UserData) "the user's data is unchanged"

    Write-Step "$Scope $deployment`: the upgraded application starts and exits, with the version hidden in its title"
    Assert-ApplicationRuns $folder $SelfContained 'Bravo for Power BI'
    Assert-True (Test-UserData) "the user's data is unchanged"
    Remove-TitleVersionHidden

    Assert-Equal 0 (Uninstall-Product $product.Code "$Scope-$deployment-remove-after-upgrade") 'the exit code of the uninstall'
    Assert-Removed $Scope $folder
    Remove-UserData
}

# The 1.0.14 uninstall deletes the data directory of the user who uninstalls, in both installation contexts, and so does
# the uninstall of this version (Test-InstallUpgradeRemove).
function Test-PreviousRemoval([string] $Scope) {
    Write-Step "$Scope`: the 1.0.14 uninstall deletes the user's data"
    Remove-UserData
    $previous = Install-Previous $Scope "$Scope-1.0.14-install-for-removal"
    Write-UserData
    Uninstall-Previous $previous "$Scope-1.0.14-remove"
    Assert-NoProduct
    Assert-True (-not (Test-Path $DataFolder)) 'the 1.0.14 uninstall deletes the data directory of the user who uninstalls'
}

# A package never upgrades an installation in the other installation context, so both products stay installed.
function Test-OtherContext([string] $InstalledScope, [string] $NewScope) {
    Write-Step "1.0.14 $InstalledScope is installed, then this version $NewScope"
    $previous = Install-Previous $InstalledScope "context-1.0.14-$InstalledScope-install"
    $exitCode = Install-Package (Get-PackagePath $NewScope $false) "context-$NewScope-install"
    $products = Get-Products
    Assert-Equal 0 $exitCode 'the exit code of the installation'
    Assert-Equal 2 $products.Count "the number of installed products, because 1.0.14 isn't replaced"
    Assert-True ($null -ne ($products | Where-Object Code -EQ $previous.Code)) "1.0.14 $InstalledScope is still installed"
    Assert-Equal $Scopes[$InstalledScope].InstallFolder (Get-RegistryValue $InstalledScope 'installFolder') "the installation folder of 1.0.14 $InstalledScope"
    Assert-Equal $Scopes[$NewScope].InstallFolder (Get-RegistryValue $NewScope 'installFolder') "the installation folder of this version $NewScope"

    Assert-Equal (Format-Choices $DefaultChoices) (Format-Choices (Get-Choices $NewScope)) "the choices of this version $NewScope"
    foreach ($product in $products) {
        Assert-Equal 0 (Uninstall-Product $product.Code "context-remove-$($product.Version)" $NoTelemetry) "the exit code of the uninstall of $($product.Name) $($product.Version)"
    }
    Assert-NoProduct
    Remove-UserData
}

# The self-contained packages install, and the application runs on the .NET runtime that they include.
function Test-SelfContained([string] $Scope) {
    $folder = $Scopes[$Scope].InstallFolder

    Write-Step "$Scope`: the package that includes the .NET runtime"
    Assert-Equal 0 (Install-Package (Get-PackagePath $Scope $true) "$Scope-selfcontained-install") 'the exit code of the installation'
    $product = Assert-Installed $Scope $folder $DefaultChoices $true
    Assert-ApplicationRuns $folder $true
    Assert-Equal 0 (Uninstall-Product $product.Code "$Scope-selfcontained-remove") 'the exit code of the uninstall'
    Assert-Removed $Scope $folder
    Remove-UserData
}

# The actions that can't be rolled back run at the end of the installation script. An uninstall that fails before
# them keeps the user's data, and Windows Installer restores the files and the registration. With rollback
# disabled, the uninstall still runs to its end.
function Test-RemovalThatFails([string] $Scope) {
    $folder = $Scopes[$Scope].InstallFolder

    Write-Step "$Scope`: an uninstall that fails after the files are removed"
    Remove-UserData
    $package = New-PackageWithFailingRemoval (Get-PackagePath $Scope $false)
    Assert-Equal 0 (Install-Package $package "$Scope-install-for-failing-removal") 'the exit code of the installation'
    $product = Assert-Installed $Scope $folder $DefaultChoices $false
    Write-UserData
    $exitCode = Uninstall-Product $product.Code "$Scope-remove-and-fail" $FailRemoval $FailingAction
    Assert-Equal 1603 $exitCode 'the exit code of the uninstall that fails'
    Assert-Installed $Scope $folder $DefaultChoices $false | Out-Null
    Assert-True (Test-UserData) "the user's data is unchanged"

    Write-Step "$Scope`: an uninstall with rollback disabled"
    Assert-Equal 0 (Uninstall-Product $product.Code "$Scope-remove-without-rollback" 'DISABLEROLLBACK=1') 'the exit code of the uninstall'
    Assert-Removed $Scope $folder
    Assert-True (-not (Test-Path $DataFolder)) 'the uninstall deletes the data directory of the user who uninstalls'
    Remove-Item $package
}

# An uninstall while a file in the data directory is in use, as WebView2 keeps its files open while the
# application runs. The RemoveUserData custom action fails, the uninstall succeeds, and the log has the cause. The
# .NET Framework exception message names the file without its folder.
function Test-RemovalWithDataInUse([string] $Scope) {
    $folder = $Scopes[$Scope].InstallFolder
    $fileInUse = 'file-in-use.txt'

    Write-Step "$Scope`: an uninstall while a file in the data directory is in use"
    Remove-UserData
    Assert-Equal 0 (Install-Package (Get-PackagePath $Scope $false) "$Scope-install-for-data-in-use") 'the exit code of the installation'
    $product = Assert-Installed $Scope $folder $DefaultChoices $false
    Write-UserData
    $name = "$Scope-remove-with-data-in-use"
    $lock = [IO.File]::Open((Join-Path $DataFolder $fileInUse), 'Create', 'Write', 'None')
    try {
        $exitCode = Uninstall-Product $product.Code $name '' 'RemoveUserData'
    }
    finally {
        $lock.Dispose()
    }
    Assert-Equal 0 $exitCode 'the exit code of the uninstall, which ignores the custom action that failed'
    Assert-Removed $Scope $folder
    $log = Get-ChildItem -Path $LogFolder -Filter "*-$name.log"
    Assert-True (Select-String -Path $log.FullName -SimpleMatch "'$fileInUse'" -Quiet) "the log names $fileInUse, which couldn't be deleted"
    Assert-True (Test-Path (Join-Path $DataFolder $fileInUse)) "$fileInUse is still there"
    Remove-UserData
}

# --- Run ----------------------------------------------------------------------------------------------------

$watch = [Diagnostics.Stopwatch]::StartNew()

Write-Step 'Telemetry is turned off on the runner'
Set-TelemetryForbidden
try {
    Test-InstallerTelemetryDefault
    Test-DataRemovalIsTheLastStep
    Test-PackageContents
    Test-InstallUpgradeRemove 'perMachine'
    Test-InstallUpgradeRemove 'perUser'
    Test-PublicProperties
    Test-UpgradeFromPrevious 'perMachine' $false 'DESKTOPSHORTCUTENABLED=0 APPLICATIONTELEMETRYENABLED=0' (New-Choices 'programMenuShortcutEnabled')
    Test-UpgradeFromPrevious 'perUser' $false 'PROGRAMMENUSHORTCUTENABLED=0' (New-Choices 'desktopShortcutEnabled', 'applicationTelemetryEnabled')
    # The self-contained per-machine package is the one that the update feed links to.
    Test-UpgradeFromPrevious 'perMachine' $true '' $DefaultChoices
    Test-PreviousRemoval 'perMachine'
    Test-PreviousRemoval 'perUser'
    Test-OtherContext 'perUser' 'perMachine'
    Test-OtherContext 'perMachine' 'perUser'
    # The self-contained per-machine package is installed by the upgrade from 1.0.14 above.
    Test-SelfContained 'perUser'
    Test-RemovalThatFails 'perMachine'
    Test-RemovalThatFails 'perUser'
    Test-RemovalWithDataInUse 'perUser'

    Write-Step 'Nothing is left'
    Assert-NoProduct
    Assert-True (-not (Test-Path $Scopes.perMachine.InstallFolder)) 'no per-machine installation folder'
    Assert-True (-not (Test-Path $Scopes.perUser.InstallFolder)) 'no per-user installation folder'
    Assert-True (-not (Test-Path $ExternalToolFile)) 'no external tool registration'
    Assert-True (@(Get-Process Bravo -ErrorAction SilentlyContinue).Count -eq 0) 'no application process'
    Assert-TelemetryForbidden
}
finally {
    Remove-Policies
}

Write-Host ''
Write-Host ("{0} checks passed in {1:N0} s." -f $script:Checks, $watch.Elapsed.TotalSeconds)
