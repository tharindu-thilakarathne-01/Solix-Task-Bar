param(
    [switch]$SelfContained
)
$ErrorActionPreference = "Stop"

$root = $PSScriptRoot
$project = Join-Path $root "SolixTaskbar\SolixTaskbar.csproj"
$publishDir = Join-Path $root "publish\win-x64"
$issPath = Join-Path $root "Installer\SolixTaskbar.iss"

$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet -and (Test-Path "C:\Program Files\dotnet\dotnet.exe")) {
    $dotnet = "C:\Program Files\dotnet\dotnet.exe"
}
if (-not $dotnet) {
    throw ".NET 10 SDK not found."
}

$isccCandidates = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
    "C:\Program Files\Inno Setup 6\ISCC.exe"
)
$iscc = $isccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) {
    throw "Inno Setup 6 (ISCC.exe) not found."
}

$scFlag = if ($SelfContained) { "true" } else { "false" }
Write-Host "1. Publishing Release win-x64 (self-contained=$scFlag)..." -ForegroundColor Cyan
if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }
& $dotnet publish $project -c Release -r win-x64 --self-contained $scFlag -o $publishDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }

Write-Host "`n2. Building Installer + Uninstaller with Inno Setup 6..." -ForegroundColor Cyan
& $iscc $issPath
if ($LASTEXITCODE -ne 0) { throw "Inno Setup build failed." }

Write-Host "`nSUCCESS! Installer created in: $(Join-Path $root 'dist')" -ForegroundColor Green
Get-ChildItem (Join-Path $root "dist") | Format-Table Name, @{Label="Size (MB)";Expression={[math]::Round($_.Length/1MB, 2)}}, LastWriteTime -AutoSize

