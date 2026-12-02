param([string]$Go = 'go')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location (Join-Path $root 'tools/tachograph-bridge')
try {
    & $Go mod download
    if ($LASTEXITCODE -ne 0) { throw 'Go dependencies could not be restored.' }
    & $Go test ./...
    if ($LASTEXITCODE -ne 0) { throw 'Tachograph parser tests failed.' }
    $name = if ($env:OS -eq 'Windows_NT') { 'tachograph-bridge.exe' } else { 'tachograph-bridge' }
    $target = Join-Path $root "backend/tools/$name"
    New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force | Out-Null
    & $Go build -trimpath -o $target .
    if ($LASTEXITCODE -ne 0) { throw 'Tachograph parser build failed.' }
} finally { Pop-Location }
