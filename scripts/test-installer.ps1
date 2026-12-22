<#
.SYNOPSIS
    Builds the installer and tests it in Windows Sandbox.

.DESCRIPTION
    Starts a sandbox, runs test-installer-sandbox.ps1 in it, shows the results and closes the sandbox. The screenshots
    and the logs of Windows Installer are in artifacts/installer-tests/output.

    Needs Windows 11 24H2 or later with Windows Sandbox turned on, and the web UI already built.

.PARAMETER KeepSandbox
    Leaves the sandbox open, to look at what went wrong or to try the package by hand.
#>
param([switch] $KeepSandbox)

$ErrorActionPreference = 'Stop'

$repository = Split-Path $PSScriptRoot
$testFolder = Join-Path $repository 'artifacts\installer-tests'
$packages = Join-Path $testFolder 'packages'
$output = Join-Path $testFolder 'output'

function Build-Installer {
    dotnet build "$repository\installer\Bravo.Installer.wixproj" --configuration Release
    if ($LASTEXITCODE -ne 0) {
        throw "The installer doesn't build."
    }

    Copy-Item "$repository\installer\bin\Release\Bravo.x64.msi" $packages
}

function Get-PreviousVersion {
    $package = Join-Path $packages 'Bravo.1.0.14.x64.msi'
    if (-not (Test-Path $package)) {
        $address = 'https://github.com/sql-bi/Bravo/releases/download/v1.0.14/Bravo.1.0.14.x64.msi'
        Invoke-WebRequest $address -OutFile $package
    }

    if ((Get-FileHash $package).Hash -ne 'B230B9E88E4ED784601C0D6C95770E959994F516E8DCA3FE4634B5E5C24DFDD6') {
        throw "$package isn't the package that was released. Delete it and try again."
    }
}

function Start-Sandbox {
    # Without a network, Bravo 1.0.14 can't send its telemetry.
    $configuration = @"
<Configuration>
  <Networking>Disable</Networking>
  <MappedFolders>
    <MappedFolder>
      <HostFolder>$PSScriptRoot</HostFolder>
      <SandboxFolder>C:\scripts</SandboxFolder>
      <ReadOnly>true</ReadOnly>
    </MappedFolder>
    <MappedFolder>
      <HostFolder>$packages</HostFolder>
      <SandboxFolder>C:\packages</SandboxFolder>
      <ReadOnly>true</ReadOnly>
    </MappedFolder>
    <MappedFolder>
      <HostFolder>$repository\installer\obj\Release\publish</HostFolder>
      <SandboxFolder>C:\published</SandboxFolder>
      <ReadOnly>true</ReadOnly>
    </MappedFolder>
    <MappedFolder>
      <HostFolder>$output</HostFolder>
      <SandboxFolder>C:\output</SandboxFolder>
      <ReadOnly>false</ReadOnly>
    </MappedFolder>
  </MappedFolders>
</Configuration>
"@
    $sandbox = (wsb start --raw --config $configuration | ConvertFrom-Json).Id
    if (-not $sandbox) {
        throw "The sandbox doesn't start. Only one can run at a time."
    }

    # The tests need a signed-in user, and the user signs in when the window of the sandbox opens. Start-Process keeps
    # that window from holding on to the output of this script, which would then never end.
    Start-Process wsb "connect --id $sandbox" -WindowStyle Hidden
    return $sandbox
}

function Invoke-SandboxCommand([string] $Sandbox, [string] $Command) {
    wsb exec --id $Sandbox --run-as ExistingLogin --command $Command | Out-Null
}

function Wait-SignIn([string] $Sandbox) {
    $deadline = (Get-Date).AddMinutes(2)
    while (-not (Test-Path "$output\signed-in.txt")) {
        if ((Get-Date) -gt $deadline) {
            throw "Nobody has signed in to the sandbox after two minutes."
        }

        Start-Sleep -Seconds 2
        Invoke-SandboxCommand $Sandbox 'cmd.exe /c echo yes > C:\output\signed-in.txt'
    }
}

if (Test-Path $output) {
    Remove-Item $output -Recurse
}
New-Item $packages, $output -ItemType Directory -Force | Out-Null

Build-Installer
Get-PreviousVersion
$sandbox = Start-Sandbox
try {
    Wait-SignIn $sandbox
    $tests = 'C:\scripts\test-installer-sandbox.ps1'
    Invoke-SandboxCommand $sandbox "powershell.exe -NoProfile -ExecutionPolicy Bypass -File $tests"
}
finally {
    if ($KeepSandbox) {
        "The sandbox is still open. To close it: wsb stop --id $sandbox"
    }
    else {
        wsb stop --id $sandbox | Out-Null
    }
}

$results = Get-Content "$output\results.txt"
$results
if ($results[-1] -ne 'All the tests passed.') {
    exit 1
}
