<#
.SYNOPSIS
    Verifies the Authenticode signature of files, and returns the thumbprint of the signing certificate.

.DESCRIPTION
    Every file must be signed, all by the same certificate, and unchanged since it was signed. The script
    throws at the first file that fails. It changes nothing.

.PARAMETER Path
    The files to verify.

.PARAMETER Thumbprint
    The thumbprint of the certificate that must have signed the files. When it is omitted, the certificate of
    the first file is the expected one.

.PARAMETER Trusted
    Also requires what the signature of a release must have: a certificate chain that Windows trusts, and a
    timestamp.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string[]] $Path,
    [string] $Thumbprint = '',
    [switch] $Trusted
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

foreach ($file in $Path) {
    $signature = Get-AuthenticodeSignature -LiteralPath $file
    if ($null -eq $signature.SignerCertificate -or $signature.Status -in 'NotSigned', 'HashMismatch') {
        throw "The file is not signed, or was changed after it was signed: $file ($($signature.Status))"
    }
    if ($Thumbprint -eq '') {
        $Thumbprint = $signature.SignerCertificate.Thumbprint
    }
    if ($signature.SignerCertificate.Thumbprint -ne $Thumbprint) {
        throw "The file is signed by another certificate, $($signature.SignerCertificate.Subject): $file"
    }
    if ($Trusted -and ($signature.Status -ne 'Valid' -or $null -eq $signature.TimeStamperCertificate)) {
        throw "The signature is not trusted, or has no timestamp: $file ($($signature.Status): $($signature.StatusMessage))"
    }
    Write-Host "Signed by $($signature.SignerCertificate.Subject) ($($signature.Status)): $file"
}

$Thumbprint
