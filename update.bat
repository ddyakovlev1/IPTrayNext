@echo off
cd /d "%~dp0"
set "LOG=%~dp0update.log"
set "DST=%LOCALAPPDATA%\Programs\IPTrayNext"
echo [%date% %time%] start > "%LOG%"
call test.bat >> "%LOG%" 2>&1
if errorlevel 1 goto fail
call build.bat >> "%LOG%" 2>&1
if errorlevel 1 goto fail
if not exist "%DST%" mkdir "%DST%"
taskkill /im IPTrayNext.exe /f >> "%LOG%" 2>&1
ping -n 2 127.0.0.1 >nul
if exist "%DST%\IPTrayNext.exe" copy /y "%DST%\IPTrayNext.exe" "%DST%\IPTrayNext.exe.bak" >> "%LOG%" 2>&1
copy /y IPTrayNext.exe "%DST%\IPTrayNext.exe" >> "%LOG%" 2>&1
if errorlevel 1 goto fail
start "" "%DST%\IPTrayNext.exe"
echo DONE >> "%LOG%"
exit /b 0
:fail
echo FAILED >> "%LOG%"
type "%LOG%"
exit /b 1
