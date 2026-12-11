#Requires -Version 7
<#
.SYNOPSIS
Installs the MSI, starts and closes the app, then uninstalls it and checks that nothing is left behind.
With -PreviousPackage, it first installs that Bravo 1.x package and checks that the MSI upgrades it.

It modifies the machine it runs on, so it only runs on GitHub Actions runners.
#>
param(
    [Parameter(Mandatory)] [string] $Package,
    [string] $PreviousPackage
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if ($env:GITHUB_ACTIONS -ne 'true') {
    throw 'This test installs and uninstalls Bravo, so it only runs on GitHub Actions runners.'
}

$UpgradeCode = '{888BDB48-B16A-4D9A-8FE6-0206897B1162}'
$ProductName = 'Bravo for Power BI'
$InstallFolder = Join-Path $env:ProgramFiles 'SQLBI\Bravo'
$LogFolder = New-Item -ItemType Directory -Force (Join-Path $env:RUNNER_TEMP 'installer-logs')
$Installer = New-Object -ComObject WindowsInstaller.Installer

function Invoke-Msiexec([string] $Name, [string[]] $Arguments) {
    $log = Join-Path $LogFolder "$Name.log"
    $process = Start-Process msiexec -ArgumentList ($Arguments + '/qn', '/l*v', "`"$log`"") -Wait -PassThru
    if ($process.ExitCode -ne 0) {
        throw "msiexec ($Name) failed with exit code $($process.ExitCode). See $log."
    }
}

function Wait-Until([scriptblock] $Condition, [string] $Description, [int] $TimeoutSeconds = 60) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ($true) {
        $result = & $Condition
        if ($result) {
            return $result
        }
        if ((Get-Date) -gt $deadline) {
            throw "Timed out after $TimeoutSeconds seconds waiting for $Description."
        }
        Start-Sleep -Milliseconds 500
    }
}

function Assert([bool] $Condition, [string] $Message) {
    if (-not $Condition) {
        throw $Message
    }
}

function Get-RelatedProducts {
    return $Installer.RelatedProducts($UpgradeCode)
}

function Get-FileHashes([string] $Folder) {
    $hashes = @{}
    foreach ($file in Get-ChildItem $Folder -Recurse -File) {
        $hashes[[IO.Path]::GetRelativePath($Folder, $file.FullName)] = (Get-FileHash $file.FullName).Hash
    }
    return $hashes
}

function Assert-InstalledFiles {
    # An administrative install extracts the package's files without registering the product.
    $image = Join-Path $env:RUNNER_TEMP 'administrative-image'
    Invoke-Msiexec 'administrative-image' '/a', "`"$Package`"", "TARGETDIR=`"$image`""
    $expected = Get-FileHashes (Join-Path $image 'PFiles64\SQLBI\Bravo')
    $actual = Get-FileHashes $InstallFolder

    $missing = @($expected.Keys | Where-Object { $actual[$_] -ne $expected[$_] })
    $extra = @($actual.Keys | Where-Object { -not $expected.ContainsKey($_) })
    Assert ($missing.Count -eq 0) "Missing or modified files: $($missing -join ', ')"
    Assert ($extra.Count -eq 0) "Unexpected files in the install folder: $($extra -join ', ')"
    Write-Host "The install folder contains exactly the $($expected.Count) files from the package."
}

function Test-Application {
    $shell = Start-Process (Join-Path $InstallFolder 'Bravo.exe') -PassThru
    # Reading Handle now keeps ExitCode available after the process exits.
    $null = $shell.Handle

    $hostProcess = Wait-Until -Description 'the host process' -Condition {
        Get-CimInstance Win32_Process -Filter "ParentProcessId = $($shell.Id) AND Name = 'Bravo.Host.exe'"
    }
    $port = Wait-Until -Description "the host's listening port" -Condition {
        Get-NetTCPConnection -OwningProcess $hostProcess.ProcessId -State Listen -ErrorAction SilentlyContinue |
            Select-Object -First 1 -ExpandProperty LocalPort
    }

    # The host serves the web UI files without the token, so the test never needs it.
    $response = Invoke-WebRequest "http://127.0.0.1:$port/"
    Assert ($response.Content -match "<title>$ProductName</title>") "The host didn't serve the home page."
    Write-Host "The host serves the home page on port $port."

    # The window title defaults to "Electron" and changes to the page's title once the page loads.
    Wait-Until -Description 'the window to show the home page' -Condition {
        $shell.Refresh()
        $shell.MainWindowTitle -eq $ProductName
    } | Out-Null
    Write-Host 'The window shows the home page.'

    Assert $shell.CloseMainWindow() "Couldn't close the window."
    Assert $shell.WaitForExit(30000) "The shell didn't exit after its window closed."
    Assert ($shell.ExitCode -eq 0) "The shell exited with code $($shell.ExitCode)."
    Wait-Until -Description 'the host to exit' -Condition {
        -not (Get-Process -Id $hostProcess.ProcessId -ErrorAction SilentlyContinue)
    } | Out-Null
    Write-Host 'Closing the window stopped both the shell and the host.'
}

function Assert-NothingLeft {
    Assert (@(Get-RelatedProducts).Count -eq 0) 'A product with the upgrade code is still registered.'
    # Skip entries of other products that can't be read.
    $entries = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*',
        'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue |
        Where-Object { $_.PSObject.Properties['DisplayName'] -and $_.DisplayName -eq $ProductName }
    Assert ($null -eq $entries) 'The product still appears in Installed apps.'
    Assert (-not (Test-Path (Join-Path $env:ProgramFiles 'SQLBI'))) 'The SQLBI folder still exists in Program Files.'
    Assert (-not (Test-Path 'HKLM:\SOFTWARE\SQLBI')) 'The SQLBI key still exists in HKLM.'
    Assert (-not (Test-Path 'HKCU:\Software\SQLBI')) 'The SQLBI key still exists in HKCU.'
    Assert (-not (Get-Process 'Bravo', 'Bravo.Host' -ErrorAction SilentlyContinue)) 'A Bravo process is still running.'
    Write-Host 'Nothing is left behind.'
}

$Package = (Resolve-Path $Package).Path
$previousProducts = @()

if ($PreviousPackage) {
    $PreviousPackage = (Resolve-Path $PreviousPackage).Path

    # Bravo 1.x sends installer telemetry to the production Application Insights resource. These properties turn
    # it off for the install, and the uninstall that runs as part of the upgrade sends nothing. The custom actions
    # also report their own errors whatever the setting, so the endpoint is blocked too.
    $telemetryHost = 'dc.services.visualstudio.com'
    # The hosts file might not end with a newline, and its last line is often a comment.
    Add-Content "$env:SystemRoot\System32\drivers\etc\hosts" "`r`n127.0.0.1 $telemetryHost"
    $addresses = [Net.Dns]::GetHostAddresses($telemetryHost) | ForEach-Object IPAddressToString
    Assert ((@($addresses) -join ',') -eq '127.0.0.1') "$telemetryHost still resolves to $($addresses -join ', ')."

    Invoke-Msiexec 'install-previous' '/i', "`"$PreviousPackage`"",
        'INSTALLERTELEMETRYENABLED=0', 'APPLICATIONTELEMETRYENABLED=0'
    $previousProducts = @(Get-RelatedProducts)
    Assert ($previousProducts.Count -eq 1) "Expected one Bravo 1.x product, found $($previousProducts.Count)."
    Write-Host "Installed $(Split-Path $PreviousPackage -Leaf)."
}

Invoke-Msiexec 'install' '/i', "`"$Package`""
$products = @(Get-RelatedProducts)
Assert ($products.Count -eq 1 -and $products[0] -notin $previousProducts) `
    "Expected only the new product, found: $($products -join ', ')"
$productCode = $products[0]
Write-Host "Installed $(Split-Path $Package -Leaf) (product code $productCode)."
Assert-InstalledFiles

if ($PreviousPackage) {
    # What 1.x installed outside its folder: the Power BI Desktop external tool file and the shortcuts.
    $previousFiles = @(
        "${env:CommonProgramFiles(x86)}\Microsoft Shared\Power BI Desktop\External Tools\bravo.pbitool.json",
        (Join-Path ([Environment]::GetFolderPath('CommonDesktopDirectory')) "$ProductName.lnk"),
        (Join-Path ([Environment]::GetFolderPath('CommonPrograms')) "$ProductName.lnk")
    )
    $left = @($previousFiles | Where-Object { Test-Path $_ })
    Assert ($left.Count -eq 0) "Bravo 1.x files are still present: $($left -join ', ')"
    Write-Host 'No Bravo 1.x files are left.'
}

Test-Application

Invoke-Msiexec 'uninstall' '/x', $productCode
Assert-NothingLeft
