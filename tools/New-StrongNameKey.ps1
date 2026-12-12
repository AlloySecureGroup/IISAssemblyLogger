<#
.SYNOPSIS
    Creates a strong-name key file (.snk) without the Windows SDK's sn.exe.
    regasm /codebase expects a strong-named assembly.
#>
param([Parameter(Mandatory = $true)][string]$Path)

$ErrorActionPreference = 'Stop'
if (Test-Path $Path) { Write-Host ('Key already exists: ' + $Path); return }

$csp = New-Object System.Security.Cryptography.CspParameters
$csp.KeyNumber = 2   # AT_SIGNATURE, same as sn.exe -k
$rsa = New-Object System.Security.Cryptography.RSACryptoServiceProvider -ArgumentList 2048, $csp
try {
    $rsa.PersistKeyInCsp = $false
    [System.IO.File]::WriteAllBytes($Path, $rsa.ExportCspBlob($true))
} finally {
    $rsa.Dispose()
}
Write-Host ('Created ' + $Path + '. Keep it private and reuse it for future builds.')
