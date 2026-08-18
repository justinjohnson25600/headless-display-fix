#Requires -RunAsAdministrator
<#
.SYNOPSIS
    Fixes "~1 fps" remote desktop on a headless Windows machine by installing a
    signed IddCx virtual display driver so the desktop actually scans out.

.DESCRIPTION
    On a headless Windows box (no monitor ever attached), Windows keeps a phantom
    "Default Monitor" so a desktop exists, but nothing is scanned out to any
    output. DXGI Desktop Duplication then delivers ZERO frames -- the host is
    literally not rendering anything to a display pipeline -- and remote desktop
    clients (Chrome Remote Desktop, Parsec, RustDesk, ...) fall back to a
    cursor/GDI trickle of a few KB/s ~ 1 fps. The client's framerate setting is
    irrelevant; this is a host-side display problem, not a network or codec one.

    This script:
      1. (optional, default on) Measures the before state with frame_counter.
      2. Downloads the signed VirtualDrivers "VDD by MTT" IddCx driver, pinned
         by release tag + SHA256 (release 25.5.2 / Signed-Driver-v24.12.24-x64.zip).
      3. Stages it to C:\VirtualDisplayDriver and writes vdd_settings.xml
         (primary mode <Resolution> @60Hz, plus 1920x1080 + 3840x2160 fallbacks).
      4. Adds the driver to the store (pnputil /add-driver /install).
      5. Creates the Root\MttVDD device node. Prefers devcon if you have it;
         otherwise compiles+uses tools\vdd_device.cs -- a ~180-line SetupAPI
         equivalent of `devcon install` (SetupDiCreateDeviceInfo +
         DIF_INSTALLDEVICE), so no devcon download is needed.
      6. Restarts the remote desktop host service so it re-selects its capture
         path, then verifies: monitor alive + Desktop Duplication frames > 0.

    If a Windows feature update ever drops the virtual display (known failure
    mode), re-running this script repairs it. Pair with uninstall-vdd.ps1 for a
    full rollback.

.PARAMETER Resolution
    Primary virtual monitor mode, "WxH". Default 2560x1600.

.PARAMETER StageDir
    Driver staging directory. Default C:\VirtualDisplayDriver.

.PARAMETER SkipDiagnosis
    Skip the before/after frame_counter measurement.

.PARAMETER SkipRestart
    Do not restart the chromoting (CRD) service at the end.

.EXAMPLE
    # Typical: elevate, run, reconnect the client
    Set-ExecutionPolicy -Scope Process Bypass -Force
    .\install-vdd.ps1 -Resolution 1920x1080

.NOTES
    Requires: elevation, Windows 10 1903+ / Windows 11, x64, internet for the
    driver download (unless the zip is already in %TEMP% -- see -ZipPath).
    Safe to re-run; idempotent.
#>
[CmdletBinding()]
param(
    [ValidatePattern('^\d+x\d+$')]
    [string]$Resolution = '2560x1600',
    [string]$StageDir   = 'C:\VirtualDisplayDriver',
    [string]$ZipPath    = '',
    [switch]$SkipDiagnosis,
    [switch]$SkipRestart
)

# --- pinned driver (release 25.5.2; the newest upstream release dropped the
#     x64 signed asset, so pin explicitly and verify SHA256) -------------------
$VddRelease = '25.5.2'
$VddAsset   = 'Signed-Driver-v24.12.24-x64.zip'
$VddSha256  = 'F93E7CE3D640C83C419B1B72D2C83B2D8E34D83E8B7BA11F3328A40D2DA82FA4'
$assetUrl   = "https://github.com/VirtualDrivers/Virtual-Display-Driver/releases/download/$VddRelease/$VddAsset"

$ErrorActionPreference = 'Stop'

# --- elevation guard (explicit: #Requires is not enforced when run via iex) ---
$id = [Security.Principal.WindowsIdentity]::GetCurrent()
if (-not [Security.Principal.WindowsPrincipal]::new($id).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Must run elevated. Open Terminal (Admin) and re-run.'
}

# --- tool dir: real dir if cloned; temp dir + self-download if run via irm|iex ---
$repoRaw = 'https://raw.githubusercontent.com/justinjohnson25600/headless-display-fix/main'
if ($PSScriptRoot) {
    $toolDir = Join-Path $PSScriptRoot 'tools'
} else {
    $toolDir = Join-Path $env:TEMP 'headless-display-fix-tools'
    New-Item -ItemType Directory -Force -Path $toolDir | Out-Null
}
function Get-ToolSource([string]$name) {
    # ensure tools\<name>.cs exists locally, downloading from the repo if needed
    $cs = Join-Path $toolDir $name
    if (-not (Test-Path $cs)) {
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        Invoke-WebRequest -Uri "$repoRaw/tools/$name" -OutFile $cs -UseBasicParsing
    }
    return $cs
}

$width, $height = $Resolution -split 'x'
$stageInf = Join-Path $StageDir 'MttVDD.inf'

function Write-Step { param($m) Write-Host "==> $m" -ForegroundColor Cyan }
function Write-Ok   { param($m) Write-Host "    $m" -ForegroundColor Green }
function Write-Warn2{ param($m) Write-Host "    $m" -ForegroundColor Yellow }

# ---------------------------------------------------------------- diagnosis
$fcExe = $null
if (-not $SkipDiagnosis) {
    $fcExe = Join-Path $toolDir 'frame_counter.exe'
    if (-not (Test-Path $fcExe)) {
        $csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
        if (Test-Path $csc) {
            & $csc -nologo -warn:0 "-out:$fcExe" (Get-ToolSource 'frame_counter.cs') | Out-Null
        }
    }
    if (Test-Path $fcExe) {
        Write-Step 'Diagnosis: Desktop Duplication frame rate (before)'
        $before = & $fcExe 5 2>&1 | Out-String
        Write-Host ($before -split "`r?`n" | Where-Object { $_ -match 'RESULT|duplication' }) -ForegroundColor DarkGray
        if ($before -match 'RESULT:.*=\s*([\d.]+)\s*fps') {
            $fps = [double]$Matches[1]
            if ($fps -gt 1) {
                Write-Warn2 "Capture path already delivers $fps fps -- you probably don't need this fix."
                $a = Read-Host '    Install anyway? (y/N)'
                if ($a -notmatch '^[Yy]') { Write-Host 'Aborted.'; exit 0 }
            } else {
                Write-Ok "Confirmed: $fps fps duplication -- no display scanout. Proceeding."
            }
        }
    }
}

# ---------------------------------------------------------------- toolchain
Write-Step 'Ensuring vdd_device.exe (devcon-equivalent) is built'
$vddDev = Join-Path $toolDir 'vdd_device.exe'
if (-not (Test-Path $vddDev)) {
    $csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    if (-not (Test-Path $csc)) { throw 'In-box csc.exe not found; please install .NET Framework 4.x' }
    & $csc -nologo -warn:0 "-out:$vddDev" (Get-ToolSource 'vdd_device.cs') | Out-Null
    if (-not (Test-Path $vddDev)) { throw 'Failed to compile vdd_device.cs' }
    Write-Ok 'compiled vdd_device.exe'
} else { Write-Ok 'already built' }

# ---------------------------------------------------------------- download
$tmp = if ($ZipPath) { $ZipPath } else { Join-Path $env:TEMP "VDD-$VddRelease.zip" }
if ($ZipPath -or -not (Test-Path $tmp)) {
    Write-Step "Downloading signed VDD by MTT ($VddRelease)"
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest -Uri $assetUrl -OutFile $tmp -UseBasicParsing
}
$hash = (Get-FileHash $tmp -Algorithm SHA256).Hash
if ($hash -ne $VddSha256) { throw "SHA256 mismatch (got $hash, want $VddSha256). Refusing to install." }
Write-Ok "SHA256 verified: $hash"

Expand-Archive -Path $tmp -DestinationPath $StageDir -Force
if (-not (Test-Path $stageInf)) {
    $nested = Get-ChildItem $StageDir -Recurse -Filter 'MttVDD.inf' | Select-Object -First 1
    if ($nested) { $stageInf = $nested.FullName } else { throw 'MttVDD.inf not found in archive' }
}
Write-Ok "staged to $StageDir"

# ---------------------------------------------------------------- settings
Write-Step "Writing vdd_settings.xml (primary ${width}x${height}@60)"
$settingsXml = @"
<?xml version='1.0' encoding='utf-8'?>
<vdd_settings>
    <monitors><count>1</count></monitors>
    <gpu><friendlyname>default</friendlyname></gpu>
    <global><g_refresh_rate>60</g_refresh_rate></global>
    <resolutions>
        <resolution><width>$width</width><height>$height</height><refresh_rate>60</refresh_rate></resolution>
        <resolution><width>1920</width><height>1080</height><refresh_rate>60</refresh_rate></resolution>
        <resolution><width>3840</width><height>2160</height><refresh_rate>60</refresh_rate></resolution>
    </resolutions>
    <options>
        <CustomEdid>false</CustomEdid><PreventSpoof>false</PreventSpoof><EdidCeaOverride>false</EdidCeaOverride>
        <HardwareCursor>true</HardwareCursor><SDR10bit>false</SDR10bit><HDRPlus>false</HDRPlus>
        <logging>false</logging><debuglogging>false</debuglogging>
    </options>
</vdd_settings>
"@
$settingsXml | Out-File (Join-Path $StageDir 'vdd_settings.xml') -Encoding ascii
Write-Ok 'settings written'

# ---------------------------------------------------------------- install
Write-Step 'Adding driver package to the store (pnputil /add-driver /install)'
$null = pnputil /add-driver $stageInf /install 2>&1
Write-Ok "pnputil exit: $LASTEXITCODE (0 = staged+installed OK)"

$existing = Get-PnpDevice -PresentOnly -ErrorAction SilentlyContinue |
            Where-Object { $_.InstanceId -like 'ROOT\DISPLAY*' -and $_.Class -eq 'Display' }
if ($existing) {
    Write-Ok "virtual display already present: $(($existing | ForEach-Object InstanceId) -join ', ')"
} else {
    Write-Step 'Creating device node Root\MttVDD'
    $devcon = Get-Command devcon.exe -ErrorAction SilentlyContinue
    if ($devcon) {
        $out = & $devcon.Source install $stageInf 'Root\MttVDD' 2>&1 | Out-String
        Write-Host $out
    } else {
        $out = & $vddDev create 'Root\MttVDD' 2>&1 | Out-String
        Write-Host $out
    }
}

# ---------------------------------------------------------------- verify
Start-Sleep -Seconds 5
Write-Step 'Verifying'
$mon = Get-PnpDevice -Class Monitor -Status OK -ErrorAction SilentlyContinue
if ($mon) {
    $mon | ForEach-Object { Write-Ok "monitor: $($_.FriendlyName)" }
} else {
    Write-Warn2 'no live monitor yet -- the node may need a scan: pnputil /scan-devices'
    $null = pnputil /scan-devices 2>&1
    Start-Sleep -Seconds 5
    $mon = Get-PnpDevice -Class Monitor -Status OK -ErrorAction SilentlyContinue
    if ($mon) { $mon | ForEach-Object { Write-Ok "monitor: $($_.FriendlyName)" } }
    else { Write-Warn2 'STILL no monitor -- see README troubleshooting section' }
}

# restart remote desktop service so it re-selects its capture path
if (-not $SkipRestart) {
    foreach ($svc in 'chromoting') {
        if (Get-Service $svc -ErrorAction SilentlyContinue) {
            Write-Step "Restarting $svc (CRD host) so it re-captures"
            Restart-Service $svc -Force
            Write-Ok "$svc $((Get-Service $svc).Status)"
        }
    }
}

# after-measurement
if (-not $SkipDiagnosis -and $fcExe -and (Test-Path $fcExe)) {
    Write-Step 'Verification: Desktop Duplication frame rate (after)'
    $after = & $fcExe 5 2>&1 | Out-String
    Write-Host ($after -split "`r?`n" | Where-Object { $_ -match 'RESULT|duplication' }) -ForegroundColor DarkGray
    if ($after -match 'RESULT:.*=\s*([\d.]+)\s*fps') {
        $fps = [double]$Matches[1]
        if ($fps -gt 1) { Write-Ok "SUCCESS: $fps fps duplication (was 0). Reconnect your client -- it should be smooth now." }
        else { Write-Warn2 'Still ~0 fps -- see README troubleshooting section.' }
    }
}

Write-Step 'Done.'
$msg = @"
Next steps:
  * Reconnect your remote desktop client (CRD: close the tab/session and reconnect).
  * Prefer a different resolution? re-run: .\install-vdd.ps1 -Resolution 1920x1080
  * Full rollback: .\uninstall-vdd.ps1
  * Health check any time (no admin): .\check-display.ps1
"@
Write-Host $msg -ForegroundColor White
