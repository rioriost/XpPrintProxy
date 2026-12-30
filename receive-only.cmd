@echo off
"%~dp0bin\XpPrintProxy.exe" --dry-run
if errorlevel 1 pause
