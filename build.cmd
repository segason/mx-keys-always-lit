@echo off
setlocal
rem Builds bin\MxKeysAlwaysLit.exe with the C# compiler that is part of Windows. Nothing to install.
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo The .NET Framework 4 compiler was not found. It is part of Windows 10 and Windows 11.
  exit /b 1
)
rem A running copy would keep the old file locked.
if exist "bin\MxKeysAlwaysLit.exe" "bin\MxKeysAlwaysLit.exe" --quit
if not exist bin mkdir bin
"%CSC%" /nologo /target:winexe /optimize+ /out:"bin\MxKeysAlwaysLit.exe" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll src\Hidpp.cs src\Backlight.cs src\Keeper.cs src\Program.cs src\Animations.cs
if errorlevel 1 (
  echo The build failed.
  exit /b 1
)
echo Built bin\MxKeysAlwaysLit.exe
exit /b 0
