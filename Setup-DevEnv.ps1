# Solix Taskbar - Development Environment Setup & Phase 1 Build Check
$ErrorActionPreference = "Stop"

Write-Host "=== Solix Taskbar Setup ===" -ForegroundColor Cyan

# Check for dotnet CLI
$dotnetCmd = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnetCmd) {
    Write-Host ".NET SDK not found. Installing Microsoft.DotNet.SDK.10 via winget..." -ForegroundColor Yellow
    winget install --id Microsoft.DotNet.SDK.10 --exact --accept-package-agreements --accept-source-agreements
    if ($LASTEXITCODE -ne 0) {
        Write-Host "Failed to install .NET 10 SDK. Please install manually from https://dotnet.microsoft.com/download/dotnet/10.0" -ForegroundColor Red
        exit 1
    }

    # Refresh PATH in current session
    $env:Path = [System.Environment]::GetEnvironmentVariable("Path", "Machine") + ";" +
                [System.Environment]::GetEnvironmentVariable("Path", "User")
    $dotnetCmd = Get-Command dotnet -ErrorAction SilentlyContinue
}

if (-not $dotnetCmd) {
    Write-Host "dotnet is still not in PATH. Please close and reopen PowerShell, then run Build-And-Run.bat." -ForegroundColor Yellow
    exit 0
}

Write-Host "Using dotnet:" -ForegroundColor Green
dotnet --version

$solutionPath = Join-Path $PSScriptRoot "SolixTaskbar.sln"
Write-Host "`nRestoring and building SolixTaskbar (Debug|x64)..." -ForegroundColor Cyan
dotnet build "$solutionPath" -c Debug -p:Platform=x64
if ($LASTEXITCODE -ne 0) {
    Write-Host "`nBuild failed. Check errors above." -ForegroundColor Red
    exit 1
}

Write-Host "`nPhase 1 build succeeded! You can now run Build-And-Run.bat." -ForegroundColor Green

