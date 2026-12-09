@echo off
setlocal
rem Stops the program and stops it starting with Windows. Deletes nothing.
cd /d "%~dp0"
if exist "bin\MxKeysAlwaysLit.exe" (
  "bin\MxKeysAlwaysLit.exe" --quit
  "bin\MxKeysAlwaysLit.exe" --autostart off
)
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v MxKeysAlwaysLit /f >nul 2>&1
echo MX Keys Always Lit is stopped and no longer starts with Windows.
echo You can delete this folder now.
if /i not "%~1"=="/quiet" pause
exit /b 0
