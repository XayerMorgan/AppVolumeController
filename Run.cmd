@echo off
setlocal EnableDelayedExpansion
cd /d "%~dp0"
set "release="
if exist "artifacts\latest.txt" set /p release=<"artifacts\latest.txt"
set "mixer=artifacts\builds\!release!\win-x64\AppVolumeController.exe"
if not exist "!mixer!" (
 echo Build first with Build.ps1. See README.md.
 pause
 exit /b 1
)
if /i "%~1"=="--demo" (
 start "" "!mixer!" --demo
) else (
 start "" "!mixer!"
)
