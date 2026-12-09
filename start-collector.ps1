param(
    [string]$Urls = "http://0.0.0.0:8080",
    [string]$DataDirectory = ""
)

$ErrorActionPreference = "Stop"

$collectorDir = Join-Path $PSScriptRoot "unity-collector"

if (-not [string]::IsNullOrWhiteSpace($DataDirectory)) {
    $env:Collector__DataDirectory = $DataDirectory
}

Write-Host "[Collector] Starting unity-collector (watch mode) on $Urls ..." -ForegroundColor Cyan

Push-Location $collectorDir
try {
    dotnet watch run --project (Join-Path $collectorDir "Collector.csproj") -- --urls $Urls
} finally {
    Pop-Location
}
