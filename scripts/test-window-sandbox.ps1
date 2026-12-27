<#
.SYNOPSIS
    Runs the window tests in Windows Sandbox. test-window.ps1 starts it, with the names of the test classes to run.
#>

$ErrorActionPreference = 'Stop'

if ($env:USERNAME -ne 'WDAGUtilityAccount') {
    throw 'This script changes a policy of the computer. Use test-window.ps1, which runs it in Windows Sandbox.'
}

function Set-WebView2Runtime {
    # The sandbox shares the files of the WebView2 Runtime with the computer, but its registry can name an older version
    # that is no longer there. An elevated process ignores the WEBVIEW2_* environment variables, so this sets a policy.
    $runtime = Get-ChildItem 'C:\Program Files (x86)\Microsoft\EdgeWebView\Application\*\msedgewebview2.exe' |
        Sort-Object { [version] $_.Directory.Name } | Select-Object -Last 1
    $policy = 'HKLM:\SOFTWARE\Policies\Microsoft\Edge\WebView2\BrowserExecutableFolder'
    New-Item $policy -Force | Out-Null
    Set-ItemProperty $policy 'Bravo.exe' $runtime.DirectoryName
    Set-ItemProperty $policy 'Bravo.Tests.exe' $runtime.DirectoryName
}

function Start-Tests([string] $Name, [string] $Filter) {
    # The policy above wins over the folder that this test chooses, so the runtime is never missing here.
    $skipped = '-method- *.CoreWebView2InitializationCompleted_ShowsErrorAndClosesWhenRuntimeIsMissing'
    $process = Start-Process C:\local-tests\Bravo.Tests.exe "$Filter $skipped" -PassThru `
        -WorkingDirectory C:\local-tests -RedirectStandardOutput "C:\output\$Name.log"
    # Without this, Windows PowerShell loses the exit code.
    $process.Handle | Out-Null
    return $process
}

function Get-Summary([string] $Name) {
    $lines = Get-Content "C:\output\$Name.log"
    $total = $lines | Where-Object { $_ -match 'Total:' }
    if (-not $total) {
        # The tests didn't run, and the output says why.
        return $lines
    }

    $lines | Where-Object { $_ -match '\[FAIL\]' } | ForEach-Object { "Failed: $($_.Trim() -replace ' \[FAIL\]')" }
    "${Name}: $($total -replace '^\s*Bravo\.Tests\s+')"
}

Set-WebView2Runtime
$env:DOTNET_ROOT = 'C:\dotnet'
# The folder that the sandbox shares with the computer is read-only, so run the tests from a copy.
Copy-Item C:\tests C:\local-tests -Recurse

# These groups take about the same time. With more of them, the tests slow each other down until they time out.
$filters = [ordered] @{
    'features' = '-namespace Bravo.Tests.Features.*'
    'shell' = '-namespace Bravo.Tests -namespace Bravo.Tests.Shell -namespace Bravo.Tests.Dialogs'
    'others' = '-namespace- Bravo.Tests.Features.* -namespace- Bravo.Tests -namespace- Bravo.Tests.Shell ' +
        '-namespace- Bravo.Tests.Dialogs'
}
if ($args) {
    $filters = [ordered] @{ 'chosen' = ($args | ForEach-Object { "-class $_" }) -join ' ' }
}

$processes = $filters.Keys | ForEach-Object { Start-Tests $_ $filters[$_] }
$processes | Wait-Process

$results = @($filters.Keys | ForEach-Object { Get-Summary $_ })
$failed = $processes | Where-Object { $_.ExitCode -ne 0 }
$results += if ($failed) { 'Some tests failed.' } else { 'All the tests passed.' }
Set-Content C:\output\results.txt $results
