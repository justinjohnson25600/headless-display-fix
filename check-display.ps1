<#
.SYNOPSIS
    Non-elevated health check for a headless Windows box's display/capture path.
.DESCRIPTION
    Reports, in one shot:
      - live monitors (PnP) and their modes
      - root-enumerated display devices (the virtual display node)
      - Desktop Duplication frames/sec  (frame_counter.exe)
      - WaitForVBlank timing per output (vblank_probe.exe)
    Interpretation:
      frame_counter 0 fps + monitors list empty = headless no-scanout problem
      frame_counter ~60 fps                     = capture path healthy
    Tools are compiled on demand with the in-box .NET compiler if missing.
#>
$ErrorActionPreference = 'SilentlyContinue'
# works cloned OR via one-liner (irm ... | iex): fall back to temp + self-download
$repoRaw = 'https://raw.githubusercontent.com/justinjohnson25600/headless-display-fix/main'
if ($PSScriptRoot) {
    $toolDir = Join-Path $PSScriptRoot 'tools'
} else {
    $toolDir = Join-Path $env:TEMP 'headless-display-fix-tools'
    New-Item -ItemType Directory -Force -Path $toolDir | Out-Null
}
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

# compile missing tools (no admin needed)
foreach ($tool in 'frame_counter','vblank_probe') {
    $exe = Join-Path $toolDir "$tool.exe"
    $src = Join-Path $toolDir "$tool.cs"
    if (-not (Test-Path $src)) {
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        Invoke-WebRequest -Uri "$repoRaw/tools/$tool.cs" -OutFile $src -UseBasicParsing
    }
    if (-not (Test-Path $exe) -and (Test-Path $src) -and (Test-Path $csc)) {
        Write-Host "compiling $tool.exe ..." -ForegroundColor DarkGray
        & $csc -nologo -warn:0 "-out:$exe" $src | Out-Null
    }
}

Write-Host '=== Live monitors (PnP) ===' -ForegroundColor Cyan
$mon = Get-PnpDevice -Class Monitor -Status OK
if (-not $mon) { Write-Host '  NONE -- no monitor is being driven. This is the headless 1-fps cause.' -ForegroundColor Red }
$mon | ForEach-Object { Write-Host "  $($_.Status)  $($_.FriendlyName)" }

Write-Host ''
Write-Host '=== Root-enumerated display devices ===' -ForegroundColor Cyan
$root = Get-PnpDevice -PresentOnly | Where-Object { $_.InstanceId -like 'ROOT\DISPLAY*' }
if (-not $root) { Write-Host '  none (no virtual display installed)' -ForegroundColor Yellow }
$root | ForEach-Object { Write-Host "  $($_.Status)  $($_.Class)  $($_.FriendlyName)  $($_.InstanceId)" }

Write-Host ''
Write-Host '=== Desktop Duplication frames (the litmus test) ===' -ForegroundColor Cyan
$fc = Join-Path $toolDir 'frame_counter.exe'
if (Test-Path $fc) {
    & $fc 5
} else {
    Write-Host '  frame_counter.exe missing and could not be compiled' -ForegroundColor Yellow
}

Write-Host ''
Write-Host '=== VBlank timing (~0ms = dead output, ~16.7ms = live @60Hz) ===' -ForegroundColor Cyan
$vb = Join-Path $toolDir 'vblank_probe.exe'
if (Test-Path $vb) { & $vb 3 } else { Write-Host '  vblank_probe.exe missing' -ForegroundColor Yellow }
