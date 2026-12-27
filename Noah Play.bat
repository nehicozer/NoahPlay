@echo off
cd /d "%~dp0"
if not exist "NoahPlay.exe" call "compilar.bat"
if not exist "NoahPlay.exe" exit /b 1
start "" "NoahPlay.exe"
