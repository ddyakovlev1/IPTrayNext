@echo off
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" exit /b 1
if not exist app.ico powershell -NoProfile -ExecutionPolicy Bypass -File make-icon.ps1
dir /s /b src\*.cs > sources.rsp
"%CSC%" /nologo /codepage:65001 /target:winexe /optimize+ /win32icon:app.ico /win32manifest:app.admin.manifest /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll /r:System.Web.Extensions.dll /r:System.Security.dll /r:System.Numerics.dll /out:IPTrayNext-admin.exe @sources.rsp
exit /b %errorlevel%
