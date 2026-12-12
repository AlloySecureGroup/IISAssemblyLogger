#Requires -RunAsAdministrator
<#
.SYNOPSIS
    Removes the AmsiAsmCapture AMSI provider (.NET build). Captured files are kept.
#>
param([switch]$RecycleAppPools)

$ErrorActionPreference = 'Continue'
$installRoot = Join-Path $env:ProgramFiles 'AmsiAsmCapture'
$dll = Join-Path $installRoot 'AmsiAsmCapture.dll'
$cfgKey = 'HKLM:\SOFTWARE\AmsiAsmCapture'

if (Test-Path $dll) {
    $regasms = @(
        (Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\RegAsm.exe'),
        (Join-Path $env:windir 'Microsoft.NET\Framework\v4.0.30319\RegAsm.exe')
    )
    foreach ($regasm in $regasms) {
        if (Test-Path $regasm) { & $regasm /nologo /unregister $dll | Out-Host }
    }
}

# Belt and braces: remove the AMSI provider entry from both views.
$clsid = '{6F28C987-E0C4-4A01-BA86-D4AB510B574C}'
Remove-Item -Path ('HKLM:\SOFTWARE\Microsoft\AMSI\Providers\' + $clsid) -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -Path ('HKLM:\SOFTWARE\WOW6432Node\Microsoft\AMSI\Providers\' + $clsid) -Recurse -Force -ErrorAction SilentlyContinue

# Put AMSI FeatureBits back the way it was, if install changed it.
$cfg = Get-ItemProperty -Path $cfgKey -ErrorAction SilentlyContinue
$amsiKey = 'HKLM:\SOFTWARE\Microsoft\AMSI'
$current = (Get-ItemProperty -Path $amsiKey -Name FeatureBits -ErrorAction SilentlyContinue).FeatureBits
if ($null -ne $cfg -and $null -ne $cfg.PreviousFeatureBits) {
    Set-ItemProperty -Path $amsiKey -Name FeatureBits -Value $cfg.PreviousFeatureBits -Type DWord
} elseif ($current -eq 2) {
    Remove-ItemProperty -Path $amsiKey -Name FeatureBits
}

if ($RecycleAppPools) {
    Import-Module WebAdministration
    Get-ChildItem IIS:\AppPools | ForEach-Object {
        if ($_.State -eq 'Started') { Restart-WebAppPool -Name $_.Name }
    }
}

# The assembly stays locked until every process that loaded it exits.
Remove-Item -Recurse -Force $installRoot -ErrorAction SilentlyContinue
if (Test-Path $installRoot) {
    Write-Warning ('Some files in ' + $installRoot + ' are still in use. Delete them after recycling or a reboot.')
}
Remove-Item -Path $cfgKey -Recurse -Force -ErrorAction SilentlyContinue
Write-Host 'Uninstalled. Captured files were left in place.'
