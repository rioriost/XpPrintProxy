@echo off
setlocal
pushd "%~dp0" || exit /b 1
if exist build.cmd (
  call build.cmd
  if errorlevel 1 goto end
)
if not exist bin\XpPrintProxy.exe goto end
bin\XpPrintProxy.exe --setup
if errorlevel 1 goto end
if exist "%LOCALAPPDATA%\XpPrintProxy\settings.json" bin\XpPrintProxy.exe --check
:end
popd
pause
