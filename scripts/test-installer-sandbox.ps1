<#
.SYNOPSIS
    Installs, upgrades and uninstalls Bravo in Windows Sandbox. test-installer.ps1 starts it.
#>

$ErrorActionPreference = 'Stop'

if ($env:USERNAME -ne 'WDAGUtilityAccount') {
    throw 'This script uninstalls Bravo and deletes its data. Use test-installer.ps1, which runs it in Windows Sandbox.'
}

Add-Type -AssemblyName System.Drawing, System.Windows.Forms

$package = 'C:\packages\Bravo.x64.msi'
$package1014 = 'C:\packages\Bravo.1.0.14.x64.msi'
$defaultFolder = 'C:\Program Files\SQLBI\Bravo'
$registrationFile = 'C:\Program Files (x86)\Common Files\Microsoft Shared\Power BI Desktop\External Tools\bravo.pbitool.json'
$version = [version] (Get-Item 'C:\published\Bravo.exe').VersionInfo.FileVersion
$userData = "$env:LOCALAPPDATA\Bravo"
$installer = New-Object -ComObject WindowsInstaller.Installer

# --- The sandbox -----------------------------------------------------------------------------------------------------

function Disable-SmartAppControl {
    # Smart App Control asks Defender about every package, but Defender is off in the sandbox, so every installation
    # would wait for two minutes: https://github.com/microsoft/Windows-Sandbox/issues/85
    Set-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\CI\Policy' VerifiedAndReputablePolicyState 0
    CiTool.exe --refresh --json | Out-Null
}

function Set-WebView2Runtime {
    # The sandbox shares the files of the WebView2 Runtime with the computer, but its registry can name an older version
    # that is no longer there. An elevated process ignores the WEBVIEW2_* environment variables, so this sets a policy.
    $runtime = Get-ChildItem 'C:\Program Files (x86)\Microsoft\EdgeWebView\Application\*\msedgewebview2.exe' |
        Sort-Object { [version] $_.Directory.Name } | Select-Object -Last 1
    $policy = 'HKLM:\SOFTWARE\Policies\Microsoft\Edge\WebView2\BrowserExecutableFolder'
    New-Item $policy -Force | Out-Null
    Set-ItemProperty $policy 'Bravo.exe' $runtime.DirectoryName
}

function Get-OutputPath([string] $Name) {
    $script:step++
    return 'C:\output\{0:00} {1}, {2}' -f $step, $testName, $Name
}

function Save-Screenshot([string] $Name) {
    $bounds = [Windows.Forms.Screen]::PrimaryScreen.Bounds
    $bitmap = New-Object Drawing.Bitmap $bounds.Width, $bounds.Height
    [Drawing.Graphics]::FromImage($bitmap).CopyFromScreen($bounds.Location, [Drawing.Point]::Empty, $bounds.Size)
    $bitmap.Save((Get-OutputPath $Name))
}

# --- Windows Installer -----------------------------------------------------------------------------------------------

function Invoke-Msiexec([string] $Arguments, [int] $ExitCode = 0) {
    $log = Get-OutputPath 'msiexec.log'
    $process = Start-Process msiexec.exe "$Arguments /norestart /l*v `"$log`"" -Wait -PassThru
    if ($process.ExitCode -ne $ExitCode) {
        throw "msiexec $Arguments returned $($process.ExitCode) instead of $ExitCode. See $log."
    }
}

function Get-InstalledVersion {
    $installer.RelatedProducts('{888BDB48-B16A-4D9A-8FE6-0206897B1162}') |
        ForEach-Object { $installer.ProductInfo($_, 'VersionString') }
}

function Copy-Package([string] $Name, [string[]] $Changes) {
    $copy = Join-Path $env:TEMP "$Name.msi"
    Copy-Item $package $copy -Force
    Set-ItemProperty $copy IsReadOnly $false

    $database = $installer.OpenDatabase($copy, 1)
    foreach ($change in $Changes) {
        $view = $database.OpenView($change)
        $view.Execute()
        $view.Close()
    }

    $summary = $database.SummaryInformation(1)
    $summary.Property(9) = [guid]::NewGuid().ToString('B').ToUpperInvariant()
    $summary.Persist()
    $database.Commit()

    # msiexec can't open the package until these objects are gone.
    $view = $summary = $database = $null
    [GC]::Collect()
    [GC]::WaitForPendingFinalizers()
    return $copy
}

function New-PackageWithVersion([version] $OtherVersion) {
    $productCode = [guid]::NewGuid().ToString('B').ToUpperInvariant()
    Copy-Package $OtherVersion @(
        "UPDATE ``Property`` SET ``Value``='$OtherVersion' WHERE ``Property``='ProductVersion'"
        "UPDATE ``Property`` SET ``Value``='$productCode' WHERE ``Property``='ProductCode'")
}

function New-FailingPackage {
    # Custom action type 19 displays an error message and ends the installation. InstallExecute applies all pending
    # changes first, so that Windows Installer has changes to roll back.
    Copy-Package 'failing' @(
        "INSERT INTO ``CustomAction`` (``Action``, ``Type``, ``Target``) VALUES ('Fail', 19, 'Failed on purpose.')"
        "INSERT INTO ``InstallExecuteSequence`` (``Action``, ``Sequence``) VALUES ('InstallExecute', 6598)"
        "INSERT INTO ``InstallExecuteSequence`` (``Action``, ``Sequence``) VALUES ('Fail', 6599)")
}

# --- Bravo -----------------------------------------------------------------------------------------------------------

function Get-BrowserProcess([string] $Filter = '*') {
    Get-CimInstance Win32_Process -Filter "Name='msedgewebview2.exe'" |
        Where-Object { $_.CommandLine -like '*\Bravo\*' -and $_.CommandLine -like $Filter }
}

function Wait-Until([string] $Description, [scriptblock] $Condition) {
    $deadline = (Get-Date).AddSeconds(30)
    while (-not (& $Condition)) {
        if ((Get-Date) -gt $deadline) {
            throw "Waited 30 seconds, but this didn't happen: $Description."
        }

        Start-Sleep -Milliseconds 500
    }
}

function Start-Bravo {
    $bravo = Start-Process "$defaultFolder\Bravo.exe" -PassThru
    # The window alone proves nothing: it also opens to say that the browser can't start.
    Wait-Until 'the browser opens the page of Bravo' { Get-BrowserProcess '*--type=renderer*' }
    # Gives the page time to load before the screenshot.
    Start-Sleep -Seconds 5
    Save-Screenshot 'running.png'
    return $bravo
}

function Close-Bravo([Diagnostics.Process] $Bravo) {
    $Bravo.CloseMainWindow() | Out-Null
    Assert-Closed $Bravo
}

# --- Assertions ------------------------------------------------------------------------------------------------------

function Assert-Equal($Expected, $Actual, [string] $What) {
    if ("$Expected" -cne "$Actual") {
        throw "${What}: expected '$Expected', found '$Actual'."
    }
}

function Assert-Closed([Diagnostics.Process] $Bravo) {
    Wait-Until 'Bravo closes' { $Bravo.HasExited }
    Wait-Until 'the browser closes with Bravo' { -not (Get-BrowserProcess) }
}

function Get-FileList([string] $Folder) {
    Get-ChildItem $Folder -Recurse -File -Force |
        ForEach-Object { '{0} {1}' -f $_.FullName.Substring($Folder.Length + 1), (Get-FileHash $_.FullName).Hash }
}

function Assert-Installed([string] $Folder = $defaultFolder) {
    Assert-Equal $version (Get-InstalledVersion) 'Installed version'

    $differences = Compare-Object (Get-FileList 'C:\published') (Get-FileList $Folder) |
        ForEach-Object { "$($_.SideIndicator) $($_.InputObject)" }
    Assert-Equal '' $differences 'Files missing (<=) and files not expected (=>)'
    Assert-Registered $Folder
}

function Assert-Registered([string] $Folder = $defaultFolder) {
    # The file is UTF-8, but Get-Content uses the system code page by default.
    $registration = [IO.File]::ReadAllText($registrationFile) | ConvertFrom-Json
    Assert-Equal 'Bravo' $registration.name 'Name of the external tool'
    Assert-Equal "$Folder\Bravo.exe" $registration.path 'Path of the external tool'
    Assert-Equal '--server="%server%" --database="%database%"' $registration.arguments 'Arguments of the external tool'
    # Every PNG file starts with the same bytes.
    Assert-Equal 'image/png;base64,iVBORw0KGgo' $registration.iconData.Substring(0, 28) 'Icon of the external tool'
}

function Assert-Choices {
    param(
        [string] $Folder = $defaultFolder,
        [string] $DesktopShortcut = '1',
        [string] $ProgramMenuShortcut = '1',
        [string] $InstallerTelemetry = '1',
        [string] $ApplicationTelemetry = '1'
    )

    $key = Get-Item 'HKLM:\Software\SQLBI\Bravo'
    Assert-Equal "$Folder\" $key.GetValue('installFolder') 'installFolder'
    Assert-Equal $DesktopShortcut $key.GetValue('desktopShortcutEnabled') 'desktopShortcutEnabled'
    Assert-Equal $ProgramMenuShortcut $key.GetValue('programMenuShortcutEnabled') 'programMenuShortcutEnabled'
    Assert-Equal $InstallerTelemetry $key.GetValue('installerTelemetryEnabled') 'installerTelemetryEnabled'
    Assert-Equal $ApplicationTelemetry $key.GetValue('applicationTelemetryEnabled') 'applicationTelemetryEnabled'
    foreach ($name in $key.GetValueNames()) {
        Assert-Equal 'String' $key.GetValueKind($name) "Type of $name"
    }

    Assert-Shortcut 'CommonDesktopDirectory' $DesktopShortcut $Folder
    Assert-Shortcut 'CommonPrograms' $ProgramMenuShortcut $Folder
}

function Assert-Shortcut([Environment+SpecialFolder] $Location, [string] $Enabled, [string] $Folder) {
    $path = Join-Path ([Environment]::GetFolderPath($Location)) 'Bravo for Power BI.lnk'
    Assert-Equal ($Enabled -eq '1') (Test-Path $path) "Shortcut in $Location"
    if ($Enabled -eq '1') {
        $target = (New-Object -ComObject WScript.Shell).CreateShortcut($path).TargetPath
        Assert-Equal "$Folder\Bravo.exe" $target "Target of the shortcut in $Location"
    }
}

function Assert-UserDataKept {
    Assert-Equal $true (Test-Path "$userData\user.txt") 'User data'
}

function Assert-Uninstalled {
    Assert-Equal '' (Get-InstalledVersion) 'Installed version'
    Assert-Equal $false (Test-Path (Split-Path $defaultFolder)) 'Installation folder'
    Assert-Equal $false (Test-Path 'HKLM:\Software\SQLBI\Bravo') 'Registry key of the computer'
    Assert-Equal $false (Test-Path 'HKCU:\Software\SQLBI\Bravo') 'Registry key of the user'
    Assert-Shortcut 'CommonDesktopDirectory' '' $defaultFolder
    Assert-Shortcut 'CommonPrograms' '' $defaultFolder
    Assert-Equal $false (Test-Path $registrationFile) 'Registration of the external tool'
}

# --- Tests -----------------------------------------------------------------------------------------------------------

function Test-Installer([string] $Name, [scriptblock] $Test) {
    $script:testName = $Name
    New-Item $userData -ItemType Directory -Force | Out-Null
    Set-Content "$userData\user.txt" 'A file of the user, which only uninstalling 1.0.14 deletes.'

    try {
        & $Test
        $result = "Passed: $Name"
    }
    catch {
        Save-Screenshot 'failed.png'
        $script:failed = $true
        $result = "FAILED: $Name`r`n        $_"
    }
    Add-Content 'C:\output\results.txt' $result

    # Leaves nothing for the next test.
    Get-Process Bravo -ErrorAction SilentlyContinue | Stop-Process -Force
    $installer.RelatedProducts('{888BDB48-B16A-4D9A-8FE6-0206897B1162}') | ForEach-Object { Invoke-Msiexec "/x $_ /qn" }
    Wait-Until 'the browser closes' { -not (Get-BrowserProcess) }
    Remove-Item $userData -Recurse -Force -ErrorAction SilentlyContinue
}

Disable-SmartAppControl
Set-WebView2Runtime

Test-Installer 'First installation' {
    Invoke-Msiexec "/i $package /qn"

    Assert-Installed
    Assert-Choices
    Close-Bravo (Start-Bravo)
}

Test-Installer 'First installation in another folder' {
    # The path contains a space and a non-ASCII character.
    $folder = 'C:\Tools\Bravo ' + [char] 0xE9
    Invoke-Msiexec "/i $package /qn INSTALLFOLDER=`"$folder`""

    Assert-Installed $folder
    Assert-Choices -Folder $folder
}

Test-Installer 'First installation that fails' {
    Invoke-Msiexec "/i $(New-FailingPackage) /qn" -ExitCode 1603

    Assert-Uninstalled
    Assert-UserDataKept
}

Test-Installer 'Repair after the external tool was deleted' {
    Invoke-Msiexec "/i $package /qn"
    Remove-Item $registrationFile

    Invoke-Msiexec "/f $package /qn"

    Assert-Installed
}

Test-Installer 'Uninstall while Bravo runs' {
    Invoke-Msiexec "/i $package /qn"
    $bravo = Start-Bravo

    Invoke-Msiexec "/x $package /qn"

    Assert-Closed $bravo
    Assert-Uninstalled
    Assert-UserDataKept
}

Test-Installer 'Upgrade from 1.0.14 while it runs' {
    Invoke-Msiexec "/i $package1014 /qn"
    $bravo = Start-Bravo

    Invoke-Msiexec "/i $package /qn"

    Assert-Closed $bravo
    Assert-Installed
    Assert-Choices
    Assert-UserDataKept
    Close-Bravo (Start-Bravo)
}

Test-Installer 'Upgrade from 1.0.14 with the choices of the user' {
    $folder = 'C:\Tools\Bravo'
    $choices = 'DESKTOPSHORTCUTENABLED=0 INSTALLERTELEMETRYENABLED=0 APPLICATIONTELEMETRYENABLED=0'
    Invoke-Msiexec "/i $package1014 /qn INSTALLFOLDER=$folder $choices"

    # Without /qn, as when the user double-clicks the package.
    Invoke-Msiexec "/i $package"

    Assert-Installed $folder
    Assert-Choices -Folder $folder -DesktopShortcut '' -InstallerTelemetry '' -ApplicationTelemetry ''
    Assert-UserDataKept
    Assert-Equal $false (Test-Path $defaultFolder) 'Default folder'
}

Test-Installer 'Upgrade from 1.0.14 that fails' {
    Invoke-Msiexec "/i $package1014 /qn DESKTOPSHORTCUTENABLED=0"
    $files = Get-FileList $defaultFolder
    $registration = Get-FileHash $registrationFile

    Invoke-Msiexec "/i $(New-FailingPackage) /qn" -ExitCode 1603

    Assert-Equal '1.0.9805.22885' (Get-InstalledVersion) 'Installed version'
    Assert-Equal $files (Get-FileList $defaultFolder) 'Files of 1.0.14'
    Assert-Equal $registration.Hash (Get-FileHash $registrationFile).Hash 'Registration of 1.0.14'
    Assert-Choices -DesktopShortcut ''
    Assert-UserDataKept
    Close-Bravo (Start-Bravo)
}

Test-Installer 'Upgrade to another build of the same version' {
    $otherBuild = New-PackageWithVersion "$($version.Major).$($version.Minor).$($version.Build).1"
    Invoke-Msiexec "/i $otherBuild /qn DESKTOPSHORTCUTENABLED=0"

    Invoke-Msiexec "/i $package /qn"

    Assert-Installed
    Assert-Choices -DesktopShortcut ''
}

Test-Installer 'Older versions are refused' {
    $newerVersion = "$($version.Major).$($version.Minor + 1).0.1"
    Invoke-Msiexec "/i $(New-PackageWithVersion $newerVersion) /qn"

    Invoke-Msiexec "/i $package /qn" -ExitCode 1603
    Invoke-Msiexec "/i $package1014 /qn" -ExitCode 1603

    Assert-Equal $newerVersion (Get-InstalledVersion) 'Installed version'
    Assert-Choices
}

Add-Content 'C:\output\results.txt' $(if ($failed) { 'Some tests failed.' } else { 'All the tests passed.' })
