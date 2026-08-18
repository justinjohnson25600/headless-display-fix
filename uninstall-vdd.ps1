#Requires -RunAsAdministrator
<#
.SYNOPSIS
    Removes the virtual display driver installed by install-vdd.ps1 (full rollback).
.DESCRIPTION
    1. Finds the root-enumerated MttVDD device node(s) and removes them
       (tools\vdd_device.exe remove, or pnputil /remove-device).
    2. Deletes the driver package from the driver store (pnputil /delete-driver).
    3. Optionally deletes the staging directory C:\VirtualDisplayDriver (-Purge).
    4. Restarts the remote desktop host service.
    WARNING: run this from a session that will survive losing the virtual
    monitor (e.g. physically attach a display first on a headless box --
    otherwise you will stream ~1 fps while uninstalling, and if anything
    fails you may lose the session entirely).
#>
[CmdletBinding()]
param(
    [switch]$Purge   # also delete C:\VirtualDisplayDriver staging dir
)

$ErrorActionPreference = 'Stop'
$toolDir = Join-Path $PSScriptRoot 'tools'
function Write-Step { param($m) Write-Host "==> $m" -ForegroundColor Cyan }
function Write-Ok   { param($m) Write-Host "    $m" -ForegroundColor Green }

# 1) remove device node(s)
Write-Step 'Removing virtual display device node(s)'
$vddDevice = $null
Get-PnpDevice -PresentOnly -ErrorAction SilentlyContinue |
    Where-Object { $_.InstanceId -match '^ROOT\\DISPLAY\\' -and $_.Class -eq 'Display' } |
    ForEach-Object {
        Write-Host "    removing $($_.InstanceId) ($($_.FriendlyName))"
        $vddDevice = $true
        & (Join-Path $toolDir 'vdd_device.exe') remove $_.InstanceId
        if ($LASTEXITCODE -ne 0) { pnputil /remove-device $_.InstanceId }
    }
if (-not $vddDevice) { Write-Ok 'no virtual display device node present' }

Start-Sleep -Seconds 3

# 2) delete driver package from the store
Write-Step 'Deleting MttVDD driver package from the driver store'
$oemInf = pnputil /enum-drivers |
    Select-String -Pattern '^(Published Name|Original Name):\s*(\S+)' |
    ForEach-Object { $_.Matches[0].Groups[2].Value } # pairwise: pub, orig, pub, orig ...
$pairs = @{}
for ($i = 0; $i -lt $oemInf.Count; $i += 2) { $pairs[$oemInf[$i+1]] = $oemInf[$i] }
if ($pairs.ContainsKey('MttVDD.inf')) {
    pnputil /delete-driver $pairs['MttVDD.inf'] /uninstall /force
    Write-Ok "deleted driver store package $($pairs['MttVDD.inf'])"
} else {
    Write-Ok 'MttVDD.inf not in driver store (already removed)'
}

# 3) purge staging dir
if ($Purge) {
    Write-Step 'Purging C:\VirtualDisplayDriver'
    Remove-Item 'C:\VirtualDisplayDriver' -Recurse -Force -ErrorAction SilentlyContinue
    Write-Ok 'staging dir removed'
}

# 4) restart remote desktop service(s)
foreach ($svc in 'chromoting') {
    if (Get-Service $svc -ErrorAction SilentlyContinue) {
        Write-Step "Restarting $svc"
        Restart-Service $svc -Force
        Write-Ok "$svc $((Get-Service $svc).Status)"
    }
}

Write-Step 'Done. Virtual display driver fully removed.'
Write-Host '    Expect the remote stream to drop back to ~1 fps on a headless box --' -ForegroundColor Yellow
Write-Host '    that is the original (broken) state, proving the cause.' -ForegroundColor Yellow
