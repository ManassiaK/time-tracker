@echo off
rem Rebuilds TimeTracker.exe on Windows using the C# compiler that ships with the .NET Framework
rem (no Visual Studio or SDK needed). Run from this folder.
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist dist mkdir dist
"%CSC%" /nologo /target:winexe /optimize+ /out:dist\TimeTracker.exe ^
  /win32icon:assets\TimeTracker.ico /win32manifest:assets\app.manifest ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll src\*.cs
if errorlevel 1 (echo Build failed. & exit /b 1)
rem the setup file for other people is the same program: a name with "Setup" in it shows the install wizard
copy /y dist\TimeTracker.exe dist\TimeTrackerSetup.exe >nul
echo Built dist\TimeTracker.exe and dist\TimeTrackerSetup.exe
