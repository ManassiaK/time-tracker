@echo off
rem Builds and runs both test suites with the C# compiler that ships with Windows. Run from this folder.
rem   tests\Tests.cs    core logic (also runs on Mono via build.sh)
rem   tests\UiTests.cs  Win32 calls, controls, main window and dialogs (Windows only; never shows a window)
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist build mkdir build
set WF=/r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll

"%CSC%" /nologo /warnaserror+ /target:library /out:build\core.dll src\Model.cs src\Store.cs src\Tracker.cs src\Service.cs src\Extract.cs src\CoreFeatures.cs src\CoreFocus.cs src\CoreReport.cs src\CoreGame.cs src\CoreBadges.cs src\CoreRewards.cs || goto :fail
"%CSC%" /nologo /warnaserror+ /out:build\tests.exe /r:build\core.dll tests\Tests.cs || goto :fail
"%CSC%" /nologo /warnaserror+ /target:library /out:build\app.dll %WF% src\*.cs || goto :fail
"%CSC%" /nologo /warnaserror+ /out:build\uitests.exe /r:build\app.dll %WF% tests\UiTests.cs || goto :fail

build\tests.exe || goto :fail
build\uitests.exe || goto :fail
echo All tests passed.
exit /b 0

:fail
echo Tests failed.
exit /b 1
