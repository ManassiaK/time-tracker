@echo off
rem A second way to build, for if Windows' own csc.exe is ever missing: the newer C# compiler from the .NET SDK
rem (https://dot.net), still as C# 5 against Windows' .NET Framework 4.x files, so the exe is the same kind. Run from this folder.
rem   build-roslyn.bat          builds dist\TimeTracker.exe
rem   build-roslyn.bat check    only checks that the app compiles this way (test.bat runs it when an SDK is installed)
rem Exit code 2 = no .NET SDK found.
setlocal
set FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
if not exist "%FW%\mscorlib.dll" set FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319
set DOTNET=%ProgramFiles%\dotnet\dotnet.exe
set ROSLYN=
for /d %%d in ("%ProgramFiles%\dotnet\sdk\*") do if exist "%%d\Roslyn\bincore\csc.dll" set "ROSLYN=%%d\Roslyn\bincore\csc.dll"
if not exist "%DOTNET%" set ROSLYN=
if not defined ROSLYN goto :nosdk
set REFS=/noconfig /nostdlib+ /r:"%FW%\mscorlib.dll" /r:"%FW%\System.dll" /r:"%FW%\System.Core.dll" /r:"%FW%\System.Drawing.dll" /r:"%FW%\System.Windows.Forms.dll"
if /i "%1"=="check" goto :check

if not exist dist mkdir dist
"%DOTNET%" "%ROSLYN%" /nologo /langversion:5 /target:winexe /optimize+ /out:dist\TimeTracker.exe /win32icon:assets\TimeTracker.ico /win32manifest:assets\app.manifest /resource:assets\site-icons.bin,TimeTracker.site-icons.bin /resource:assets\pepper.png,TimeTracker.pepper.png /resource:assets\badge-art.bin,TimeTracker.badge-art.bin /resource:assets\fonts\GoogleSansFlex-Regular.ttf,TimeTracker.font-regular.ttf /resource:assets\fonts\GoogleSansFlex-Medium.ttf,TimeTracker.font-medium.ttf /resource:assets\fonts\GoogleSansFlex-Bold.ttf,TimeTracker.font-bold.ttf %REFS% src\*.cs
if errorlevel 1 (echo Build failed. & exit /b 1)
echo Built dist\TimeTracker.exe with the .NET SDK's compiler
exit /b 0

:check
if not exist build mkdir build
"%DOTNET%" "%ROSLYN%" /nologo /langversion:5 /warnaserror+ /target:library /out:build\roslyn-check.dll /resource:assets\site-icons.bin,TimeTracker.site-icons.bin /resource:assets\pepper.png,TimeTracker.pepper.png /resource:assets\badge-art.bin,TimeTracker.badge-art.bin /resource:assets\fonts\GoogleSansFlex-Regular.ttf,TimeTracker.font-regular.ttf /resource:assets\fonts\GoogleSansFlex-Medium.ttf,TimeTracker.font-medium.ttf /resource:assets\fonts\GoogleSansFlex-Bold.ttf,TimeTracker.font-bold.ttf %REFS% src\*.cs || exit /b 1
exit /b 0

:nosdk
echo No .NET SDK found: install one from https://dot.net, or build with build.bat.
exit /b 2
