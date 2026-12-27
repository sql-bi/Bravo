<#
.SYNOPSIS
    Runs the window tests in Windows Sandbox, under the same conditions as in CI.

.DESCRIPTION
    Builds tests/Bravo.Tests, starts a sandbox, runs test-window-sandbox.ps1 in it, shows the results and closes the
    sandbox. As in CI, the tests run as administrator, on a Windows with its default settings, where File Explorer hides
    file name extensions. Bravo's window doesn't open on this computer. The complete output of the tests is in
    artifacts/window-tests/output.

    Needs Windows 11 24H2 or later with Windows Sandbox turned on, and the web UI already built.

.PARAMETER Class
    Runs only the test classes with these names, which can start or end with an asterisk.

.PARAMETER KeepSandbox
    Leaves the sandbox open, to look at what went wrong.

.EXAMPLE
    ./scripts/test-window.ps1 -Class *FilePickerTests, *SaveVpaxTests
#>
param([string[]] $Class, [switch] $KeepSandbox)

$ErrorActionPreference = 'Stop'

$repository = Split-Path $PSScriptRoot
$output = Join-Path $repository 'artifacts\window-tests\output'
$dotnet = Split-Path (Get-Command dotnet).Source

function Build-Tests {
    dotnet build "$repository\tests\Bravo.Tests\Bravo.Tests.csproj" --configuration Release
    if ($LASTEXITCODE -ne 0) {
        throw "The tests don't build."
    }
}

function Start-Sandbox {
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
      <HostFolder>$dotnet</HostFolder>
      <SandboxFolder>C:\dotnet</SandboxFolder>
      <ReadOnly>true</ReadOnly>
    </MappedFolder>
    <MappedFolder>
      <HostFolder>$repository\artifacts\bin\Bravo.Tests\release</HostFolder>
      <SandboxFolder>C:\tests</SandboxFolder>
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
    # Until the user has signed in, wsb reports an error for every command.
    wsb exec --id $Sandbox --run-as ExistingLogin --command $Command 2>&1 | Out-Null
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
New-Item $output -ItemType Directory -Force | Out-Null

Build-Tests
$sandbox = Start-Sandbox
try {
    Wait-SignIn $sandbox
    # "pwsh -File" passes several names as a single one, with the commas in it.
    $tests = "C:\scripts\test-window-sandbox.ps1 $($Class -split ',' -join ' ')"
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
