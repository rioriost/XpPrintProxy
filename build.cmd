@echo off
setlocal
pushd "%~dp0" || exit /b 1
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Windows .NET Framework 64-bit csc.exe was not found.
  goto fail
)
if not exist bin mkdir bin
set "FLAGS=/nologo /noconfig /target:exe /platform:x64 /optimize+ /codepage:65001 /warn:4 /warnaserror+ /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Runtime.Serialization.dll /r:System.Xml.dll"
"%CSC%" %FLAGS% /out:bin\ProxyTests.exe /main:XpPrintProxy.Tests src\Settings.cs src\Receiver.cs src\Program.cs tests\Tests.cs
if errorlevel 1 goto fail
bin\ProxyTests.exe
if errorlevel 1 goto fail
"%CSC%" %FLAGS% /out:bin\XpPrintProxy.exe src\Settings.cs src\Receiver.cs src\Program.cs
if errorlevel 1 goto fail
copy /y test-page.ps bin\test-page.ps >nul || goto fail
echo Built bin\XpPrintProxy.exe
popd
exit /b 0
:fail
echo Build or tests FAILED.
popd
exit /b 1
