<#
.SYNOPSIS
    Installs, upgrades and removes the installer packages for real, and checks what each step leaves.

.DESCRIPTION
    The script changes the machine it runs on: it installs and removes Bravo, per machine and per user,
    writes in the data folder of the application, and forbids telemetry with a policy of the computer while
    it runs. It runs on a runner of GitHub Actions and nowhere else.

    Every step is a silent installation, as a deployment tool runs it, with the telemetry of the installer
    turned off. The log of each run of Windows Installer is kept in the log folder.

.PARAMETER PackagesFolder
    The folder with the four packages under test.

.PARAMETER PreviousFolder
    The folder with the packages of 1.0.14 that use the installed runtime, per machine and per user.

.PARAMETER Version
    The semantic version of the packages under test, which names their files and is in the title of the
    window, such as 1.1.0 or 1.1.0-beta.1.

.PARAMETER FileVersion
    The version of the files of the application, which is the version of the product, such as 1.1.0.185.

.PARAMETER SignerThumbprint
    The thumbprint of the certificate that the build signed with. When it is given, the test checks that the
    installed files of the host carry its signature.

.PARAMETER LogFolder
    Where the logs of Windows Installer go.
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
    throw 'This script installs and removes Bravo. It runs on a runner of GitHub Actions only.'
}

# The packages that use the installed runtime need the three runtimes of .NET 10, which the image of the
# runner has: nothing is installed for them.
$installedRuntimes = dotnet --list-runtimes
foreach ($runtime in 'Microsoft.NETCore.App', 'Microsoft.AspNetCore.App', 'Microsoft.WindowsDesktop.App') {
    if (-not ($installedRuntimes -match "^$runtime 10\.")) { throw "The runner has no $runtime 10." }
}

$UpgradeCode = '{888BDB48-B16A-4D9A-8FE6-0206897B1162}'
$RegistryKey = 'Software\SQLBI\Bravo'
$ChoiceNames = 'desktopShortcutEnabled', 'programMenuShortcutEnabled', 'installerTelemetryEnabled', 'applicationTelemetryEnabled'
$DataFolder = Join-Path $env:LOCALAPPDATA 'Bravo'
$ExternalToolFile = Join-Path ${env:CommonProgramFiles(x86)} 'Microsoft Shared\Power BI Desktop\External Tools\bravo.pbitool.json'

# What differs between the two installation contexts.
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

function Get-PackagePath([string] $Scope, [bool] $SelfContained) {
    $runtime = if ($SelfContained) { '' } else { '-frameworkdependent' }
    $path = Join-Path $PackagesFolder "Bravo.$Version.x64$runtime$($Scopes[$Scope].Suffix).msi"
    if (-not (Test-Path $path)) { throw "The package is missing: $path" }
    return $path
}

function Get-PreviousPackagePath([string] $Scope) {
    $path = Join-Path $PreviousFolder "Bravo.1.0.14.x64-frameworkdependent$($Scopes[$Scope].Suffix).msi"
    if (-not (Test-Path $path)) { throw "The package of 1.0.14 is missing: $path" }
    return $path
}

# Runs Windows Installer with no dialog and no restart, and returns its exit code. ExpectedFailure names an
# action that the test itself makes fail.
function Invoke-WindowsInstaller([string] $Arguments, [string] $Name, [string] $ExpectedFailure = '') {
    $script:LogNumber++
    $log = Join-Path $LogFolder ('{0:00}-{1}.log' -f $script:LogNumber, $Name)
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $process = Start-Process -FilePath 'msiexec.exe' -ArgumentList "$Arguments /qn /norestart /l*v `"$log`"" -Wait -PassThru
    Write-Host ("    msiexec {0} -> exit code {1} in {2:N0} s" -f $Arguments, $process.ExitCode, $watch.Elapsed.TotalSeconds)

    # The custom actions, in the order in which the log says that they went into the script. The log has no such
    # line for the moment a rollback action runs.
    $actions = @(Select-String -Path $log -Pattern 'Executing op: CustomActionSchedule\(Action=([^,]+),' |
        ForEach-Object { $_.Matches[0].Groups[1].Value })
    if ($actions.Count -gt 0) { Write-Host "    actions in the script: $($actions -join ', ')" }

    # A package ignores the result of its actions, so an action that failed shows in the log alone.
    $failed = @(Select-String -Path $log -Pattern 'returned actual error code' | ForEach-Object { $_.Line })
    if ($ExpectedFailure -ne '') {
        $expected = "*CustomAction $ExpectedFailure returned actual error code*"
        Assert-True (@($failed -like $expected).Count -eq 1) "the action $ExpectedFailure failed, once"
        $failed = @($failed -notlike $expected)
    }
    if ($failed.Count -gt 0) {
        throw "An action of the package failed:`n  $($failed -join "`n  ")"
    }

    return $process.ExitCode
}

# The packages are release builds, and the installer sends its events for real whenever who installs leaves its
# check box on, whatever the policies say: every installation on the runner turns it off. 1.0.14 also sends at
# a removal, whatever was chosen at the installation, so every removal of it is told not to as well.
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

# Installs a package of 1.0.14, which is the only product then, and returns that product.
function Install-Previous([string] $Scope, [string] $Name, [string] $Properties = '') {
    $exitCode = Install-Package (Get-PreviousPackagePath $Scope) $Name $Properties
    Assert-Equal 0 $exitCode 'the exit code of the installation of 1.0.14'
    return (Get-Products)[0]
}

function Uninstall-Previous($Product, [string] $Name) {
    Assert-Equal 0 (Uninstall-Product $Product.Code $Name $NoTelemetry) 'the exit code of the removal of 1.0.14'
}

$script:Installer = New-Object -ComObject WindowsInstaller.Installer

function Get-InstallerProperty([string] $Name, [object[]] $Arguments) {
    return $script:Installer.GetType().InvokeMember($Name, 'GetProperty', $null, $script:Installer, $Arguments)
}

function Invoke-ComMethod($Object, [string] $Name, [object[]] $Arguments = @()) {
    return $Object.GetType().InvokeMember($Name, 'InvokeMethod', $null, $Object, $Arguments)
}

# Runs a statement on the tables of a package and returns the first field of its first row, when it has one: a
# number, or with Text what the field holds.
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

# Runs the script block on the tables of a package, which it is given. Mode 0 opens them read only, 1 in a
# transaction that the block commits.
function Use-PackageDatabase([string] $Package, [int] $Mode, [scriptblock] $Use) {
    $database = Invoke-ComMethod $script:Installer 'OpenDatabase' @([string] $Package, $Mode)
    try {
        & $Use $database
    }
    finally {
        # Windows Installer opens the file only after this process has let it go.
        [Runtime.InteropServices.Marshal]::FinalReleaseComObject($database) | Out-Null
        [GC]::Collect()
        [GC]::WaitForPendingFinalizers()
    }
}

# The action that the test adds to a copy of a package, and the property that turns it on.
$FailingAction = 'FailRemoval'
$FailRemoval = 'FAILREMOVAL=1'

# A copy of a package, changed by the script block, which is given its tables. What a test needs of a package
# that the package does not have is added here, to the copy: no package that the build makes has it.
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

# A copy of a package whose removal fails when FAILREMOVAL=1 is on its command line: a program that ends with
# an error, in the script, as the step after the one that removes the files and the registration, and before
# what a package does at the end of the script, which cannot be taken back.
function New-PackageWithFailingRemoval([string] $Package) {
    return New-ChangedPackage $Package 'failing-removal' {
        param($database)
        $removeFiles = Invoke-PackageStatement $database 'SELECT `Sequence` FROM `InstallExecuteSequence` WHERE `Action` = ''RemoveFiles'''
        $taken = Invoke-PackageStatement $database ('SELECT `Sequence` FROM `InstallExecuteSequence` WHERE `Sequence` = {0}' -f ($removeFiles + 1))
        Assert-True ($null -eq $taken) 'no action of the package is the step after RemoveFiles'

        # 1074: a program that a property names (50), run in the script (1024) as who removes. Its exit code
        # is not ignored.
        Invoke-PackageStatement $database ('INSERT INTO `Property` (`Property`, `Value`) VALUES (''FailRemovalProgram'', ''{0}'')' -f $env:ComSpec)
        Invoke-PackageStatement $database ('INSERT INTO `CustomAction` (`Action`, `Type`, `Source`, `Target`) VALUES (''{0}'', 1074, ''FailRemovalProgram'', ''/c exit 1'')' -f $FailingAction)
        Invoke-PackageStatement $database ('INSERT INTO `InstallExecuteSequence` (`Action`, `Condition`, `Sequence`) VALUES (''{0}'', ''REMOVE="ALL" AND FAILREMOVAL="1"'', {1})' -f $FailingAction, ($removeFiles + 1))
    }
}

function New-PackageCode {
    return "{$([guid]::NewGuid().ToString().ToUpperInvariant())}"
}

# A copy of a package as another build of the same commit makes it: the same version and the same files,
# another product code and another package code, which are what each build gives a package.
function New-OtherBuild([string] $Package) {
    return New-ChangedPackage $Package 'other-build' {
        param($database)
        Invoke-PackageStatement $database ('UPDATE `Property` SET `Value` = ''{0}'' WHERE `Property` = ''ProductCode''' -f (New-PackageCode))

        # 9: the revision number of the summary information, which is the package code. 1: one value changes.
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

# The installed products of the UpgradeCode, of both installation contexts.
function Get-Products {
    $products = @()
    foreach ($code in @(Get-InstallerProperty 'RelatedProducts' @($UpgradeCode))) {
        # InstalledProductName and VersionString: what Windows Installer registered for the installed product,
        # from the properties that it also writes for Installed apps.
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
    Assert-Equal $Scopes[$Scope].ProductName $products[0].Name 'the name of the product'
    Assert-Equal $Scopes[$Scope].ProductName $products[0].InstalledName 'the name in Installed apps'
    Assert-Equal $FileVersion $products[0].Version 'the version of the product, the one in Installed apps'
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

# The choices as a package writes them, in the order of the names: 1 for the ones named, nothing for the others.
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

# Everything that a package of this version installs, with the choices given.
function Assert-Installed([string] $Scope, [string] $InstallFolder, $ExpectedChoices, [bool] $SelfContained) {
    $product = Assert-SingleProduct $Scope
    $executable = Join-Path $InstallFolder 'Bravo.exe'

    Assert-Equal $FileVersion (Get-Item $executable).VersionInfo.FileVersion 'the version of the file of Bravo.exe'
    $files = 'Bravo.dll', 'WebView2Loader.dll', 'wwwroot\index.html', 'wwwroot\js\main.js', 'wwwroot\css\main.css',
        'policies\bravo.admx', 'policies\sqlbi.admx', 'policies\en-US\bravo.adml', 'policies\en-US\sqlbi.adml'
    foreach ($file in $files) {
        Assert-True (Test-Path (Join-Path $InstallFolder $file)) "$file is installed"
    }
    if ($SignerThumbprint -ne '') {
        # The files of the host: the package holds the ones that the build signed, and not older ones.
        $hostFiles = @($executable) + @((Get-ChildItem -Path $InstallFolder -Filter 'Bravo*.dll').FullName)
        & (Join-Path $PSScriptRoot '..\Confirm-Signature.ps1') -Path $hostFiles -Thumbprint $SignerThumbprint | Out-Null
        Assert-True $true "the $($hostFiles.Count) installed files of the host carry the signature of the build"
    }
    foreach ($entry in 'Bravo.Setup.CA.dll', 'Bravo.Setup.dll', 'Bravo.xml', 'runtimes', 'it') {
        Assert-True (-not (Test-Path (Join-Path $InstallFolder $entry))) "$entry is not installed"
    }
    Assert-Equal $SelfContained (Test-Path (Join-Path $InstallFolder 'coreclr.dll')) 'the package carries the .NET runtime'

    Assert-Equal $InstallFolder (Get-RegistryValue $Scope 'installFolder') 'the registry value installFolder'
    Assert-Equal (Format-Choices $ExpectedChoices) (Format-Choices (Get-Choices $Scope)) 'the choices in the registry'

    $desktopTarget = if ($ExpectedChoices.desktopShortcutEnabled -eq '1') { $executable } else { $null }
    $programMenuTarget = if ($ExpectedChoices.programMenuShortcutEnabled -eq '1') { $executable } else { $null }
    Assert-Equal $desktopTarget (Get-ShortcutTarget $Scopes[$Scope].Desktop $Scope) 'the target of the desktop shortcut'
    Assert-Equal $programMenuTarget (Get-ShortcutTarget $Scopes[$Scope].ProgramMenu $Scope) 'the target of the Start menu shortcut'

    $tool = Read-ExternalTool
    if ($Scope -eq 'perMachine') {
        Assert-True ($null -ne $tool) 'the external tool is registered'
        Assert-Equal $executable $tool.path 'the executable of the external tool registration'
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

# --- The data of the user -----------------------------------------------------------------------------------

$UserDataFiles = [ordered]@{
    'usersettings.json' = '{ "marker": "settings of the test" }'
    'any-file.txt'      = 'a file of the test'
}

function Write-UserData {
    New-Item -ItemType Directory -Force $DataFolder | Out-Null
    foreach ($name in $UserDataFiles.Keys) { Set-Content -Path (Join-Path $DataFolder $name) -Value $UserDataFiles[$name] }
}

# A file that was emptied has no text to read: it is not as it was.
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

# The value with which a user of 1.0.x hides the version in the title of the window. No package writes it,
# and a removal leaves it.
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
        if ($process.HasExited) { throw "Bravo ended with exit code $($process.ExitCode) before it showed its window." }
        if ($watch.Elapsed.TotalSeconds -gt 60) { $process.Kill(); throw 'Bravo did not show its window in 60 seconds.' }
        Start-Sleep -Milliseconds 200
        $process.Refresh()
    }
    return $process
}

# The engine of the webview holds files of the data folder for a moment after the application has ended.
function Wait-WebViewEnd {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while ($watch.Elapsed.TotalSeconds -lt 30) {
        $left = @(Get-CimInstance Win32_Process -Filter "Name = 'msedgewebview2.exe'" | Where-Object { $_.CommandLine -like "*$DataFolder*" })
        if ($left.Count -eq 0) { return }
        Start-Sleep -Milliseconds 500
    }
    throw 'The processes of the webview did not end in 30 seconds.'
}

# Starts the installed application, checks which build and which runtime it is, and closes its window.
function Assert-ApplicationRuns([string] $InstallFolder, [bool] $SelfContained, [string] $Title = "Bravo for Power BI - v$Version") {
    $process = Start-Application $InstallFolder
    try {
        Assert-Equal $Title $process.MainWindowTitle 'the title of the window, the one of a release build'
        $runtime = ($process.Modules | Where-Object { $_.ModuleName -eq 'coreclr.dll' }).FileName
        $carried = $runtime.StartsWith($InstallFolder, [StringComparison]::OrdinalIgnoreCase)
        Assert-Equal $SelfContained $carried "the .NET runtime is the one of the package ($runtime)"
        $process.CloseMainWindow() | Out-Null
    }
    catch {
        if (-not $process.HasExited) { $process.Kill() }
        throw
    }
    Assert-ApplicationEnds $process 'the application ends when its window is closed'
    $log = Get-ChildItem (Join-Path $DataFolder 'Logs') -Filter '*.log' | Sort-Object LastWriteTimeUtc | Select-Object -Last 1
    Assert-True ($null -ne $log -and (Select-String -Path $log.FullName -Pattern 'Telemetry is off: Policy.' -SimpleMatch -Quiet)) 'the log of the run says that the policy turned telemetry off'
}

# The application ends by itself, with success unless told otherwise, and the processes of its webview with it.
function Assert-ApplicationEnds($Process, [string] $What, [int] $ExitCode = 0) {
    try {
        Assert-True ($Process.WaitForExit(15000)) $What
        Assert-Equal $ExitCode $Process.ExitCode 'the exit code of the application'
    }
    finally {
        if (-not $Process.HasExited) { $Process.Kill() }
    }
    Wait-WebViewEnd
    Assert-True (-not (Test-Path (Join-Path $DataFolder 'Telemetry'))) 'the application kept no telemetry to send'
}

# The key of the policies of the computer, which the runner does not have: the script writes it at its start
# and removes it at its end.
$PolicyVendorKey = 'SOFTWARE\Policies\SQLBI'
$PolicyKey = 'SOFTWARE\Policies\SQLBI\Bravo\OptionSettings'
$TelemetryPolicyName = 'TelemetryEnabled'

# The packages are release builds, which send to the telemetry of the product: the policy of the computer
# forbids it to the application for the whole run. The installer does not read it.
function Set-TelemetryForbidden {
    Assert-True ($null -eq [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey($PolicyVendorKey)) 'the runner has no policy of SQLBI'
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
    Assert-Equal 0 $value 'the policy of the computer that forbids telemetry'
}

function Remove-Policies {
    [Microsoft.Win32.Registry]::LocalMachine.DeleteSubKeyTree($PolicyVendorKey, $false)
}

function New-PolicyDenyRule {
    $user = [Security.Principal.WindowsIdentity]::GetCurrent().User
    return [Security.AccessControl.RegistryAccessRule]::new($user, [Security.AccessControl.RegistryRights]::QueryValues, [Security.AccessControl.AccessControlType]::Deny)
}

# The rule is changed with the rights to read and change the permissions alone: opening the key to read is denied.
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

# Policies of the computer that the application cannot read, as permissions that an administrator set wrong
# leave them: the installed application tells it and ends with exit code 5, before its window.
function Assert-UnreadablePoliciesStopTheStart([string] $InstallFolder) {
    Assert-TelemetryForbidden
    try {
        Set-PolicyDenyRule $true
        $process = Start-Application $InstallFolder
        try {
            Assert-Equal 'Bravo for Power BI' $process.MainWindowTitle 'the title of the message that the policies cannot be read'
            $process.CloseMainWindow() | Out-Null
        }
        catch {
            if (-not $process.HasExited) { $process.Kill() }
            throw
        }
        Assert-ApplicationEnds $process 'the application ends when its message is closed' 5
    }
    finally {
        Set-PolicyDenyRule $false
    }
    Assert-TelemetryForbidden
}

# --- Scenarios ----------------------------------------------------------------------------------------------

# What an installation of this script chooses: the defaults of a first installation, but the telemetry of the
# installer.
$DefaultChoices = New-Choices 'desktopShortcutEnabled', 'programMenuShortcutEnabled', 'applicationTelemetryEnabled'

# Who installs with no property finds the check box of the telemetry of the installer checked, as in 1.0.x. The
# installations of this script turn it off, so the tables of the packages say it.
function Test-InstallerTelemetryDefault {
    Write-Step 'The telemetry of the installer is on in a first installation with no property'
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

# The removal of the data of a user cannot be taken back: it is the last step of the script, so that no step
# after it can fail a removal that has already removed the data.
function Test-DataRemovalIsTheLastStep {
    Write-Step 'The removal of the data of a user is the last step of the script'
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

# A first installation, the application, an upgrade while the application runs, the removal.
function Test-InstallUpgradeRemove([string] $Scope) {
    $folder = $Scopes[$Scope].InstallFolder

    Write-Step "$Scope`: a first installation"
    Remove-UserData
    Assert-NoProduct
    Assert-Equal 0 (Install-Package (Get-PackagePath $Scope $false) "$Scope-install") 'the exit code of the installation'
    $first = Assert-Installed $Scope $folder $DefaultChoices $false

    Write-Step "$Scope`: the installed application starts and ends"
    Assert-ApplicationRuns $folder $false

    Write-Step "$Scope`: the installed application does not start with policies that it cannot read"
    Assert-UnreadablePoliciesStopTheStart $folder

    # The other build has the version of the installed one: Windows Installer compares three numbers, and
    # the package replaces a product of its own version, as a release replaces a preview of it.
    Write-Step "$Scope`: another build of this version is installed while the application runs"
    Write-UserData
    $other = New-OtherBuild (Get-PackagePath $Scope $false)
    $running = Start-Application $folder
    try {
        $exitCode = Install-Package $other "$Scope-upgrade-while-running"
        Assert-Equal 0 $exitCode 'the exit code of the upgrade: no restart of Windows is asked for'
    }
    catch {
        if (-not $running.HasExited) { $running.Kill() }
        throw
    }
    Remove-Item $other
    Assert-ApplicationEnds $running 'the running application was closed'
    Assert-True (@(Get-Process Bravo -ErrorAction SilentlyContinue).Count -eq 0) 'the application is not started again'
    $product = Assert-Installed $Scope $folder $DefaultChoices $false
    Assert-True ($product.Code -ne $first.Code) 'the other build replaced the first one: it is another product'
    Assert-True (Test-UserData) 'the data of the user is as it was'

    Write-Step "$Scope`: the removal"
    Assert-Equal 0 (Uninstall-Product $product.Code "$Scope-remove") 'the exit code of the removal'
    Assert-Removed $Scope $folder
    Assert-True (-not (Test-Path $DataFolder)) 'the removal removes the data folder of who removes, as the removal of 1.0.14 does'
}

# The public properties of 1.0.x on the command line: the same line gives 1.0.14 and this version the same
# choices, shortcuts and folder.
function Test-PublicProperties {
    $folder = 'C:\Bravo Custom\'
    $properties = "INSTALLFOLDER=`"$($folder.TrimEnd('\'))`" DESKTOPSHORTCUTENABLED=0 PROGRAMMENUSHORTCUTENABLED=1 $NoTelemetry APPLICATIONTELEMETRYENABLED=no TELEMETRYUSERID=someone"
    $expected = New-Choices 'programMenuShortcutEnabled'

    Write-Step 'perMachine: the public properties, given to 1.0.14'
    $previous = Install-Previous 'perMachine' 'properties-1.0.14-install' $properties
    $previousChoices = Format-Choices (Get-Choices 'perMachine')
    $previousFolder = Get-RegistryValue 'perMachine' 'installFolder'
    $previousDesktop = $null -ne (Get-ShortcutTarget $Scopes.perMachine.Desktop 'perMachine')
    $previousProgramMenu = $null -ne (Get-ShortcutTarget $Scopes.perMachine.ProgramMenu 'perMachine')
    Write-Host "    1.0.14: folder='$previousFolder' $previousChoices desktop=$previousDesktop programMenu=$previousProgramMenu"
    Uninstall-Previous $previous 'properties-1.0.14-remove'
    Assert-NoProduct

    Write-Step 'perMachine: the same public properties, given to this version'
    Assert-Equal 0 (Install-Package (Get-PackagePath 'perMachine' $false) 'properties-install' $properties) 'the exit code of the installation'
    $product = Assert-Installed 'perMachine' $folder $expected $false
    Assert-Equal $previousChoices (Format-Choices (Get-Choices 'perMachine')) 'the choices, as 1.0.14 wrote them'
    Assert-Equal $previousFolder (Get-RegistryValue 'perMachine' 'installFolder') 'the folder, as 1.0.14 wrote it'
    Assert-Equal $previousDesktop ($null -ne (Get-ShortcutTarget $Scopes.perMachine.Desktop 'perMachine')) 'a desktop shortcut, as with 1.0.14'
    Assert-Equal $previousProgramMenu ($null -ne (Get-ShortcutTarget $Scopes.perMachine.ProgramMenu 'perMachine')) 'a Start menu shortcut, as with 1.0.14'

    Assert-Equal 0 (Uninstall-Product $product.Code 'properties-remove') 'the exit code of the removal'
    Assert-Removed 'perMachine' $folder
}

# 1.0.14 installed with some choices turned off, the data of a user with the version hidden in the title, then
# this version over it.
function Test-UpgradeFromPrevious([string] $Scope, [string] $Properties, $ExpectedChoices) {
    $folder = $Scopes[$Scope].InstallFolder

    Write-Step "$Scope`: 1.0.14 is installed, with $Properties"
    Remove-UserData
    $previous = Install-Previous $Scope "$Scope-1.0.14-install" $Properties
    Assert-Equal '1.0.9805.22885' $previous.Version 'the version of the product of 1.0.14'
    Assert-Equal $folder (Get-RegistryValue $Scope 'installFolder') 'the folder of 1.0.14'
    $previousChoices = Format-Choices (Get-Choices $Scope)
    Write-Host "    1.0.14: $previousChoices"
    Write-UserData
    Set-TitleVersionHidden

    Write-Step "$Scope`: this version is installed over 1.0.14"
    Assert-Equal 0 (Install-Package (Get-PackagePath $Scope $false) "$Scope-upgrade-from-1.0.14") 'the exit code of the upgrade'
    $product = Assert-Installed $Scope $folder $ExpectedChoices $false
    Assert-True ($product.Code -ne $previous.Code) '1.0.14 is no longer installed'
    Assert-Equal $previousChoices (Format-Choices (Get-Choices $Scope)) 'the choices, as 1.0.14 wrote them'
    Assert-True (Test-UserData) 'the data of the user is as it was'

    Write-Step "$Scope`: the upgraded application starts and ends, with the version hidden in its title"
    Assert-ApplicationRuns $folder $false 'Bravo for Power BI'
    Assert-True (Test-UserData) 'the data of the user is as it was'
    Remove-TitleVersionHidden

    Assert-Equal 0 (Uninstall-Product $product.Code "$Scope-remove-after-upgrade") 'the exit code of the removal'
    Assert-Removed $Scope $folder
    Remove-UserData
}

# What the removal of 1.0.14 does to the data of the user: what a user of 1.0.x sees today.
function Show-PreviousRemoval([string] $Scope) {
    Write-Step "$Scope`: what the removal of 1.0.14 leaves of the data of the user"
    Remove-UserData
    $previous = Install-Previous $Scope "$Scope-1.0.14-install-for-removal"
    Write-UserData
    Uninstall-Previous $previous "$Scope-1.0.14-remove"
    Assert-NoProduct
    Write-Host "    OBSERVED: after the removal of 1.0.14 $Scope, the data folder exists: $(Test-Path $DataFolder); the data is as it was: $(Test-UserData)"
    Remove-UserData
}

# A package never upgrades an installation of the other context: both stay installed.
function Test-OtherContext([string] $InstalledScope, [string] $NewScope) {
    Write-Step "1.0.14 $InstalledScope is installed, then this version $NewScope"
    $previous = Install-Previous $InstalledScope "context-1.0.14-$InstalledScope-install"
    $exitCode = Install-Package (Get-PackagePath $NewScope $false) "context-$NewScope-install"
    Write-Host "    OBSERVED: the installation of this version $NewScope beside 1.0.14 $InstalledScope ends with exit code $exitCode"
    $products = Get-Products
    Assert-Equal 0 $exitCode 'the exit code of the installation'
    Assert-Equal 2 $products.Count 'the number of installed products: 1.0.14 is not replaced'
    Assert-True ($null -ne ($products | Where-Object Code -EQ $previous.Code)) "1.0.14 $InstalledScope is still installed"
    Assert-Equal $Scopes[$InstalledScope].InstallFolder (Get-RegistryValue $InstalledScope 'installFolder') "the folder of 1.0.14 $InstalledScope"
    Assert-Equal $Scopes[$NewScope].InstallFolder (Get-RegistryValue $NewScope 'installFolder') "the folder of this version $NewScope"

    Write-Host "    OBSERVED: the choices of this version $NewScope beside 1.0.14: $(Format-Choices (Get-Choices $NewScope))"
    foreach ($product in $products) {
        Assert-Equal 0 (Uninstall-Product $product.Code "context-remove-$($product.Version)" $NoTelemetry) "the exit code of the removal of $($product.Name) $($product.Version)"
    }
    Assert-NoProduct
    Remove-UserData
}

# The packages that carry the .NET runtime install, and the application runs on that runtime.
function Test-SelfContained([string] $Scope) {
    $folder = $Scopes[$Scope].InstallFolder

    Write-Step "$Scope`: the package that carries the .NET runtime"
    Assert-Equal 0 (Install-Package (Get-PackagePath $Scope $true) "$Scope-selfcontained-install") 'the exit code of the installation'
    $product = Assert-Installed $Scope $folder $DefaultChoices $true
    Assert-ApplicationRuns $folder $true
    Assert-Equal 0 (Uninstall-Product $product.Code "$Scope-selfcontained-remove") 'the exit code of the removal'
    Assert-Removed $Scope $folder
    Remove-UserData
}

# What a removal cannot take back is done at the end of its script: a removal that fails before it leaves the
# data of the user, and Windows Installer puts back the files and the registration. Where it takes nothing
# back, the removal goes to its end all the same.
function Test-RemovalThatFails([string] $Scope) {
    $folder = $Scopes[$Scope].InstallFolder

    Write-Step "$Scope`: a removal that fails after the files are removed"
    Remove-UserData
    $package = New-PackageWithFailingRemoval (Get-PackagePath $Scope $false)
    Assert-Equal 0 (Install-Package $package "$Scope-install-for-failing-removal") 'the exit code of the installation'
    $product = Assert-Installed $Scope $folder $DefaultChoices $false
    Write-UserData
    $exitCode = Uninstall-Product $product.Code "$Scope-remove-and-fail" $FailRemoval $FailingAction
    Assert-Equal 1603 $exitCode 'the exit code of the removal that fails'
    Assert-Installed $Scope $folder $DefaultChoices $false | Out-Null
    Assert-True (Test-UserData) 'the data of the user is as it was'

    Write-Step "$Scope`: a removal with rollback disabled"
    Assert-Equal 0 (Uninstall-Product $product.Code "$Scope-remove-without-rollback" 'DISABLEROLLBACK=1') 'the exit code of the removal'
    Assert-Removed $Scope $folder
    Assert-True (-not (Test-Path $DataFolder)) 'the removal removes the data folder of who removes'
    Remove-Item $package
}

# A removal while a file of the data folder is in use, as the webview of a running application holds its files:
# the action that removes the folder fails, the removal does not, and the log says why. The message of .NET
# Framework names the file without its folder.
function Test-RemovalWithDataInUse([string] $Scope) {
    $folder = $Scopes[$Scope].InstallFolder
    $fileInUse = 'file-in-use.txt'

    Write-Step "$Scope`: a removal while a file of the data folder is in use"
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
    Assert-Equal 0 $exitCode 'the exit code of the removal: the action that failed is ignored'
    Assert-Removed $Scope $folder
    $log = Get-ChildItem -Path $LogFolder -Filter "*-$name.log"
    Assert-True (Select-String -Path $log.FullName -SimpleMatch "'$fileInUse'" -Quiet) "the log names $fileInUse, which could not be removed"
    Assert-True (Test-Path (Join-Path $DataFolder $fileInUse)) "$fileInUse is left"
    Remove-UserData
}

# --- Run ----------------------------------------------------------------------------------------------------

$watch = [Diagnostics.Stopwatch]::StartNew()

Write-Step 'Telemetry is forbidden on the runner'
Set-TelemetryForbidden
try {
    Test-InstallerTelemetryDefault
    Test-DataRemovalIsTheLastStep
    Test-InstallUpgradeRemove 'perMachine'
    Test-InstallUpgradeRemove 'perUser'
    Test-PublicProperties
    Test-UpgradeFromPrevious 'perMachine' 'DESKTOPSHORTCUTENABLED=0 APPLICATIONTELEMETRYENABLED=0' (New-Choices 'programMenuShortcutEnabled')
    Test-UpgradeFromPrevious 'perUser' 'PROGRAMMENUSHORTCUTENABLED=0' (New-Choices 'desktopShortcutEnabled', 'applicationTelemetryEnabled')
    Show-PreviousRemoval 'perMachine'
    Show-PreviousRemoval 'perUser'
    Test-OtherContext 'perUser' 'perMachine'
    Test-OtherContext 'perMachine' 'perUser'
    Test-SelfContained 'perMachine'
    Test-SelfContained 'perUser'
    Test-RemovalThatFails 'perMachine'
    Test-RemovalThatFails 'perUser'
    Test-RemovalWithDataInUse 'perUser'

    Write-Step 'Nothing is left'
    Assert-NoProduct
    Assert-True (-not (Test-Path $Scopes.perMachine.InstallFolder)) 'no folder of an installation per machine'
    Assert-True (-not (Test-Path $Scopes.perUser.InstallFolder)) 'no folder of an installation per user'
    Assert-True (-not (Test-Path $ExternalToolFile)) 'no external tool registration'
    Assert-True (@(Get-Process Bravo -ErrorAction SilentlyContinue).Count -eq 0) 'no process of the application'
    Assert-TelemetryForbidden
}
finally {
    Remove-Policies
}

Write-Host ''
Write-Host ("{0} checks passed in {1:N0} s." -f $script:Checks, $watch.Elapsed.TotalSeconds)
