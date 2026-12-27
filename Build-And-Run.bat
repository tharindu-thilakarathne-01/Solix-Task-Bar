@echo off
title Solix Taskbar - Build and Run
cd /d "%~dp0"

where dotnet >nul 2>nul
if %errorlevel% neq 0 (
    echo [ERROR] .NET 10 SDK not found in PATH.
    echo Run Setup-DevEnv.ps1 first or install Microsoft.DotNet.SDK.10.
    pause
    exit /b 1
)

echo Building Solix Taskbar (Debug x64)...
dotnet build "SolixTaskbar.sln" -c Debug -p:Platform=x64
if %errorlevel% neq 0 (
    echo.
    echo [ERROR] Build failed!
    pause
    exit /b 1
)

echo.
echo Launching Solix Taskbar...
dotnet run --project "SolixTaskbar\SolixTaskbar.csproj" -c Debug -p:Platform=x64 --no-build
if %errorlevel% neq 0 (
    echo.
    echo [ERROR] Application exited with an error.
    pause
)

