@echo off
rem Double-click to remove Before You Send from Revit 2026.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0uninstall.ps1" %*
pause
