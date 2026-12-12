#Requires -RunAsAdministrator
<#
.SYNOPSIS
    Installs the AmsiAsmCapture AMSI provider (.NET Framework 4.8 build).

.PARAMETER OutputDir
    Where captured images and captures.tsv are written.

.PARAMETER ProcessFilter
    ';'-separated exe names to capture in. "*" means every process that uses AMSI.

.PARAMETER MaxSizeMB
    Largest image to save.

.PARAMETER AllowUnsignedProviders
    Sets HKLM\SOFTWARE\Microsoft\AMSI\FeatureBits = 0x2 so Windows loads an
    unsigned provider. Applies to ALL AMSI providers on the machine: lab use only.

.PARAMETER RecycleAppPools
    Recycles every started IIS application pool so w3wp picks up the provider.
#>
param(
    [string]$OutputDir = 'C:\ProgramData\AmsiAsmCapture',
    [string]$ProcessFilter = 'w3wp.exe',
    [int]$MaxSizeMB = 64,
    [switch]$AllowUnsignedProviders,
    [switch]$RecycleAppPools
)

$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$installRoot = Join-Path $env:ProgramFiles 'AmsiAsmCapture'
$dll = Join-Path $installRoot 'AmsiAsmCapture.dll'

# 1. Copy the assembly somewhere every app pool identity can read.
$src = Join-Path $here 'bin\AmsiAsmCapture.dll'
if (-not (Test-Path $src)) { throw ('Missing ' + $src + '. Run build.cmd first.') }
New-Item -ItemType Directory -Force -Path $installRoot | Out-Null
Copy-Item $src $dll -Force

# 2. Configuration (64-bit view; 32-bit processes read the same values).
$cfgKey = 'HKLM:\SOFTWARE\AmsiAsmCapture'
New-Item -Path $cfgKey -Force | Out-Null
Set-ItemProperty -Path $cfgKey -Name OutputDir -Value $OutputDir -Type String
Set-ItemProperty -Path $cfgKey -Name ProcessFilter -Value $ProcessFilter -Type String
Set-ItemProperty -Path $cfgKey -Name MaxSizeMB -Value $MaxSizeMB -Type DWord

# 3. Output folder. App pool identities (members of IIS_IUSRS) may create and
#    append files but not read or delete them. Admins and SYSTEM get full control.
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
& icacls.exe $OutputDir /inheritance:r `
    /grant:r '*S-1-5-18:(OI)(CI)F' `
    /grant:r '*S-1-5-32-544:(OI)(CI)F' `
    /grant:r '*S-1-5-32-568:(OI)(CI)(W,RA)' | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'icacls failed on the output folder.' }

# 4. Unsigned provider opt-in (only if asked).
if ($AllowUnsignedProviders) {
    $amsiKey = 'HKLM:\SOFTWARE\Microsoft\AMSI'
    New-Item -Path $amsiKey -Force | Out-Null
    $old = (Get-ItemProperty -Path $amsiKey -Name FeatureBits -ErrorAction SilentlyContinue).FeatureBits
    if ($null -ne $old) {
        Set-ItemProperty -Path $cfgKey -Name PreviousFeatureBits -Value $old -Type DWord
    }
    Set-ItemProperty -Path $amsiKey -Name FeatureBits -Value 2 -Type DWord
    Write-Warning 'AMSI FeatureBits set to 0x2: unsigned AMSI providers can now load on this machine.'
}

# 5. Register for COM in both registry views. regasm writes the COM class
#    (InprocServer32 = mscoree.dll) and the assembly's ComRegisterFunction adds
#    HKLM\SOFTWARE\Microsoft\AMSI\Providers\{6F28C987-...}.
$regasms = @(
    (Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\RegAsm.exe'),
    (Join-Path $env:windir 'Microsoft.NET\Framework\v4.0.30319\RegAsm.exe')
)
foreach ($regasm in $regasms) {
    if (-not (Test-Path $regasm)) { continue }
    & $regasm /nologo /codebase $dll | Out-Host
    if ($LASTEXITCODE -ne 0) { throw ('RegAsm failed: ' + $regasm) }
}

# 6. AMSI loads providers when a process first initializes AMSI, so running
#    worker processes need a recycle.
if ($RecycleAppPools) {
    Import-Module WebAdministration
    Get-ChildItem IIS:\AppPools | ForEach-Object {
        if ($_.State -eq 'Started') { Restart-WebAppPool -Name $_.Name }
    }
    Write-Host 'Recycled all started application pools.'
} else {
    Write-Host 'Recycle your application pools (or run iisreset) so w3wp loads the provider.'
}

Write-Host ('Installed. Captures go to ' + $OutputDir)
