@echo off
setlocal
rem Builds the program, makes it start with Windows and starts it now.
rem Keep this folder where it is afterwards: Windows starts the program from here.
cd /d "%~dp0"
call "%~dp0build.cmd"
if errorlevel 1 goto failed
"bin\MxKeysAlwaysLit.exe" --autostart on
if errorlevel 1 goto failed
start "" "bin\MxKeysAlwaysLit.exe"
echo.
echo MX Keys Always Lit is running: look for the key icon near the clock.
echo It starts with Windows from now on. Run uninstall.cmd to remove it.
if /i not "%~1"=="/quiet" pause
exit /b 0

:failed
echo.
echo The installation did not finish.
if /i not "%~1"=="/quiet" pause
exit /b 1
