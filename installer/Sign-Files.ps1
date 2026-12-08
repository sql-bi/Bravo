<#
.SYNOPSIS
    Signs files with Authenticode, and then verifies each signature.

.DESCRIPTION
    The installer package build calls this script when the BravoSigning MSBuild property is set. Stage.targets
    calls it for the host files and the custom action library before a package contains them, and
    Bravo.Installer.wixproj calls it for each package. -Signing selects the certificate.

    KeyVault is the publisher's code signing certificate, stored in Azure Key Vault, for a release. AzureSignTool
    signs with it and adds an RFC 3161 timestamp, so that the signature stays valid after the certificate
    expires. It needs these environment variables:
        BRAVO_SIGNING_VAULT_URL      The URL of the vault.
        BRAVO_SIGNING_CERTIFICATE    The name of the certificate in the vault.
        BRAVO_SIGNING_TOKEN          An access token for the vault, for an identity that is allowed to sign.

    TestCertificate is a certificate in the current user's certificate store, for a run that publishes nothing.
    The signature has no timestamp, because it's verified only during the same run. It needs this environment
    variable:
        BRAVO_SIGNING_THUMBPRINT     The thumbprint of the certificate in Cert:\CurrentUser\My.

.PARAMETER Signing
    The certificate to sign with, KeyVault or TestCertificate.

.PARAMETER Path
    The files to sign.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [ValidateSet('KeyVault', 'TestCertificate')] [string] $Signing,
    [Parameter(Mandatory, ValueFromRemainingArguments)] [string[]] $Path
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Get-RequiredVariable([string] $Name) {
    $value = [Environment]::GetEnvironmentVariable($Name)
    if ([string]::IsNullOrWhiteSpace($value)) {
        throw "The environment variable $Name isn't set. Signing with $Signing requires it."
    }

    $value
}

foreach ($file in $Path) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) {
        throw "The file to sign isn't there: $file"
    }
}

# Each file is verified right after it's signed, so a missing or invalid signature fails the build.
$confirm = Join-Path $PSScriptRoot 'Confirm-Signature.ps1'

switch ($Signing) {
    'KeyVault' {
        $vault = Get-RequiredVariable 'BRAVO_SIGNING_VAULT_URL'
        $certificate = Get-RequiredVariable 'BRAVO_SIGNING_CERTIFICATE'
        $token = Get-RequiredVariable 'BRAVO_SIGNING_TOKEN'

        # AzureSignTool is a local .NET tool in the repository (.config/dotnet-tools.json), which "dotnet tool
        # restore" installs.
        dotnet tool run azuresigntool sign `
            --azure-key-vault-url $vault `
            --azure-key-vault-certificate $certificate `
            --azure-key-vault-accesstoken $token `
            --file-digest sha256 `
            --timestamp-rfc3161 'http://timestamp.digicert.com' `
            --timestamp-digest sha256 `
            @Path
        if ($LASTEXITCODE -ne 0) {
            throw "AzureSignTool exited with code $LASTEXITCODE."
        }

        # A release file must have a signature that Windows trusts, with a timestamp.
        & $confirm -Path $Path -Trusted | Out-Null
    }

    'TestCertificate' {
        $thumbprint = Get-RequiredVariable 'BRAVO_SIGNING_THUMBPRINT'
        $certificate = Get-Item -LiteralPath "Cert:\CurrentUser\My\$thumbprint"

        foreach ($file in $Path) {
            Set-AuthenticodeSignature -LiteralPath $file -Certificate $certificate -HashAlgorithm SHA256 | Out-Null
        }
        & $confirm -Path $Path -Thumbprint $thumbprint | Out-Null
    }
}
