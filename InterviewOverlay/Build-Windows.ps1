param()

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'Core\InterviewOverlay.csproj'
$outputDirectory = Join-Path $PSScriptRoot 'dist\InterviewOverlay-win-x64'

dotnet publish $project -p:PublishProfile=Windows
if ($LASTEXITCODE -ne 0) {
    throw "Windows publish failed (exit code $LASTEXITCODE)."
}

# Provide an obvious entry point alongside the portable executable.
$launcher = @'
@echo off
cd /d "%~dp0"
start "" "%~dp0InterviewOverlay.exe"
'@
Set-Content -LiteralPath (Join-Path $outputDirectory 'Start InterviewOverlay.cmd') -Value $launcher -Encoding Ascii
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'README.md') -Destination $outputDirectory -Force
Write-Host "Windows app ready: $outputDirectory"
Write-Host 'Double-click Start InterviewOverlay.cmd or InterviewOverlay.exe to launch.'
