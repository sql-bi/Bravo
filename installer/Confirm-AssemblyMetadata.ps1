<#
.SYNOPSIS
    Verifies that assemblies have a value for an assembly metadata key, without showing the value.

.DESCRIPTION
    Every assembly must have an AssemblyMetadataAttribute with the key and a value that isn't empty. The script reads
    the attributes with System.Reflection.Metadata, so it doesn't load the assemblies and can read an assembly for any
    target framework. It throws at the first assembly that fails. It prints the key and the file name, never the
    value, and it changes nothing.

.PARAMETER Key
    The key of the AssemblyMetadataAttribute that every assembly must have.

.PARAMETER Path
    The assemblies to verify.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Key,
    [Parameter(Mandatory, ValueFromRemainingArguments)] [string[]] $Path
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName System.Reflection.Metadata

# The value is only checked for emptiness, so it never leaves this function.
function Test-AssemblyMetadata([string] $File, [string] $Key) {
    # The PE reader disposes the file stream.
    $peReader = [Reflection.PortableExecutable.PEReader]::new([IO.File]::OpenRead($File))
    try {
        if (-not $peReader.HasMetadata) {
            throw "The file isn't a .NET assembly: $File"
        }

        $reader = [Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($peReader)
        foreach ($handle in $reader.GetAssemblyDefinition().GetCustomAttributes()) {
            $attribute = $reader.GetCustomAttribute($handle)

            # AssemblyMetadataAttribute is defined in another assembly, so the attribute constructor is a member
            # reference whose parent is a type reference.
            if ($attribute.Constructor.Kind -ne [Reflection.Metadata.HandleKind]::MemberReference) {
                continue
            }
            $constructor = $reader.GetMemberReference([Reflection.Metadata.MemberReferenceHandle] $attribute.Constructor)
            if ($constructor.Parent.Kind -ne [Reflection.Metadata.HandleKind]::TypeReference) {
                continue
            }
            $type = $reader.GetTypeReference([Reflection.Metadata.TypeReferenceHandle] $constructor.Parent)
            if ($reader.GetString($type.Namespace) -cne 'System.Reflection' -or
                $reader.GetString($type.Name) -cne 'AssemblyMetadataAttribute') {
                continue
            }

            # The attribute value is the prolog 0x0001 followed by the constructor's two string arguments, the key
            # and the value (ECMA-335, partition II, section 23.3).
            $blob = $reader.GetBlobReader($attribute.Value)
            if ($blob.ReadUInt16() -ne 1 -or $blob.ReadSerializedString() -cne $Key) {
                continue
            }
            if (-not [string]::IsNullOrEmpty($blob.ReadSerializedString())) {
                return $true
            }
        }

        return $false
    }
    finally {
        $peReader.Dispose()
    }
}

foreach ($file in $Path) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) {
        throw "The assembly isn't there: $file"
    }
    if (-not (Test-AssemblyMetadata $file $Key)) {
        throw "The assembly has no value for the assembly metadata key ${Key}: $file"
    }
    Write-Host "The assembly has a value for the assembly metadata key ${Key}: $file"
}
