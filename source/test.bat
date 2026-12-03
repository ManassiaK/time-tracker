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
rem the dev tools (tools\tools.bat) must keep compiling as the app changes
"%CSC%" /nologo /warnaserror+ /out:build\shots.exe /r:build\app.dll %WF% tools\shots.cs || goto :fail
"%CSC%" /nologo /warnaserror+ /out:build\glyphs.exe /r:build\app.dll %WF% tools\glyphs.cs || goto :fail
"%CSC%" /nologo /warnaserror+ /out:build\sim.exe /r:build\core.dll /r:System.Core.dll tools\sim.cs || goto :fail
"%CSC%" /nologo /warnaserror+ /out:build\counts.exe /r:build\core.dll tools\counts.cs || goto :fail

build\tests.exe || goto :fail
build\uitests.exe || goto :fail
echo All tests passed.
exit /b 0

:fail
echo Tests failed.
exit /b 1
