@echo off

cd /d "%~dp0InterviewOverlay\dist\InterviewOverlay-win-x64"

if not exist "InterviewOverlay.exe" (

  echo App not built. Run InterviewOverlay\Build-Windows.ps1 first.

  pause

  exit /b 1

)

start "" "InterviewOverlay.exe"
