@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0eng\build.ps1" %*
exit /b %errorlevel%
