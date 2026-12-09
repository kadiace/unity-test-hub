$ErrorActionPreference = "Stop"

$dashboardDir = Join-Path $PSScriptRoot "unity-dashboard"

if (-not (Test-Path (Join-Path $dashboardDir "node_modules"))) {
    Write-Host "[Dashboard] Installing dependencies with pnpm..." -ForegroundColor Cyan
    Push-Location $dashboardDir
    try {
        pnpm install
    } finally {
        Pop-Location
    }
}

Write-Host "[Dashboard] Starting unity-dashboard at http://127.0.0.1:5000 ..." -ForegroundColor Green

Push-Location $dashboardDir
try {
    pnpm run dev
} finally {
    Pop-Location
}
