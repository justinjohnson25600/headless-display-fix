# Build all tools with the in-box .NET Framework compiler (no SDK needed).
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File .\build-tools.ps1
$ErrorActionPreference = 'Stop'
$toolDir = Join-Path $PSScriptRoot 'tools'
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { throw "csc.exe not found at $csc" }

foreach ($src in Get-ChildItem $toolDir -Filter '*.cs') {
    $exe = [IO.Path]::ChangeExtension($src.FullName, '.exe')
    Write-Host "building $($src.Name) -> $(Split-Path $exe -Leaf) ..." -ForegroundColor Cyan
    & $csc -nologo -warn:0 "-out:$exe" $src.FullName
    if ($LASTEXITCODE -ne 0) { throw "compile failed: $($src.Name)" }
    Write-Host "  ok" -ForegroundColor Green
}
Write-Host 'All tools built.' -ForegroundColor Green
