@echo off
rem Rebuilds TimeTracker.exe on Windows using the C# compiler that ships with the .NET Framework
rem (no Visual Studio or SDK needed). Run from this folder.
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist dist mkdir dist
"%CSC%" /nologo /target:winexe /optimize+ /out:dist\TimeTracker.exe ^
  /win32icon:assets\TimeTracker.ico /win32manifest:assets\app.manifest /resource:assets\site-icons.bin,TimeTracker.site-icons.bin /resource:assets\pepper.png,TimeTracker.pepper.png /resource:assets\badge-art.bin,TimeTracker.badge-art.bin /resource:assets\fonts\GoogleSansFlex-Regular.ttf,TimeTracker.font-regular.ttf /resource:assets\fonts\GoogleSansFlex-Medium.ttf,TimeTracker.font-medium.ttf /resource:assets\fonts\GoogleSansFlex-Bold.ttf,TimeTracker.font-bold.ttf ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll src\*.cs
if errorlevel 1 (echo Build failed. & exit /b 1)
rem the setup file for other people is the same program: a name with "Setup" in it shows the install wizard
copy /y dist\TimeTracker.exe dist\TimeTrackerSetup.exe >nul
rem (only .NET calls, no cmdlets: Windows PowerShell started from PowerShell 7 can fail to load its own modules)
rem version.txt goes on the downloads page next to the setup file: the version, then the setup file's SHA-256 (CoreUpdate.cs)
powershell -NoProfile -Command "$f=[IO.Path]::GetFullPath('dist\TimeTrackerSetup.exe'); $h=[BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash([IO.File]::ReadAllBytes($f))).Replace('-','').ToLower(); [IO.File]::WriteAllText([IO.Path]::GetFullPath('dist\version.txt'), [Diagnostics.FileVersionInfo]::GetVersionInfo($f).ProductVersion + [char]10 + $h + [char]10)"
if errorlevel 1 (echo Could not write dist\version.txt. & exit /b 1)
echo Built dist\TimeTracker.exe, dist\TimeTrackerSetup.exe and dist\version.txt
