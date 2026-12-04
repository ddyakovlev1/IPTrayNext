@echo off
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" exit /b 1
dir /s /b src\*.cs > sources.rsp
"%CSC%" /nologo /codepage:65001 /target:exe /main:IPTray.Tests.TestRunner /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll /r:System.Web.Extensions.dll /r:System.Security.dll /r:System.Numerics.dll /out:tests\IPTrayNext.Tests.exe @sources.rsp tests\TestRunner.cs tests\Tests.cs
if errorlevel 1 exit /b 1
tests\IPTrayNext.Tests.exe
exit /b %errorlevel%
