@echo off
setlocal
set "MARKDOWNSPY_BUILD_SCRIPT=%~dp0eng\build.ps1"
powershell.exe -NoProfile -ExecutionPolicy Bypass -Command ^
  "& $env:MARKDOWNSPY_BUILD_SCRIPT %*; if (!$?) { if ($LASTEXITCODE) { exit $LASTEXITCODE }; exit 1 }"
exit /b %errorlevel%
