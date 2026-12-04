@echo off
rem Builds and runs both test suites with the C# compiler that ships with Windows. Run from this folder.
rem   tests\Tests*.cs   core logic (also runs on Mono via build.sh); TestsGame.cs has the game tests
rem   tests\UiTests*.cs  Win32 calls, controls, main window and dialogs (Windows only; never shows a window)
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist build mkdir build
set WF=/r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll

"%CSC%" /nologo /warnaserror+ /target:library /out:build\core.dll src\Model.cs src\Store*.cs src\Tracker.cs src\Service.cs src\Extract.cs src\Core*.cs || goto :fail
"%CSC%" /nologo /warnaserror+ /out:build\tests.exe /r:build\core.dll tests\Tests*.cs || goto :fail
"%CSC%" /nologo /warnaserror+ /target:library /out:build\app.dll %WF% src\*.cs || goto :fail
"%CSC%" /nologo /warnaserror+ /out:build\uitests.exe /r:build\app.dll %WF% tests\UiTests*.cs || goto :fail
rem the backup build (build-roslyn.bat: the .NET SDK's compiler, as C# 5) must keep working; checked when an SDK is installed
call "%~dp0build-roslyn.bat" check >nul
if errorlevel 2 (echo No .NET SDK: the backup build was not checked.) else if errorlevel 1 (call "%~dp0build-roslyn.bat" check & goto :fail)
rem the dev tools (tools\tools.bat) must keep compiling as the app changes
"%CSC%" /nologo /warnaserror+ /out:build\shots.exe /r:build\app.dll %WF% tools\shots.cs || goto :fail
"%CSC%" /nologo /warnaserror+ /out:build\glyphs.exe /r:build\app.dll %WF% tools\glyphs.cs || goto :fail
"%CSC%" /nologo /warnaserror+ /out:build\video.exe /r:build\app.dll %WF% tools\video.cs || goto :fail
"%CSC%" /nologo /warnaserror+ /main:Look /out:build\look.exe /r:build\app.dll %WF% tools\look.cs tools\shots.cs || goto :fail
"%CSC%" /nologo /warnaserror+ /out:build\sim.exe /r:build\core.dll /r:System.Core.dll tools\sim.cs || goto :fail
"%CSC%" /nologo /warnaserror+ /out:build\counts.exe /r:build\core.dll tools\counts.cs || goto :fail

build\tests.exe || goto :fail
rem "test.bat ci" is what GitHub runs after every push: everything must compile and the core tests must pass. The window
rem tests and the pictures depend on the screen, and its machines have a small one, so there they are reported, not counted.
if /i "%1"=="ci" goto :ci
build\uitests.exe || goto :fail
rem every view as a picture, compared pixel for pixel with the reference in tools\out\look\base (tools\tools.bat look)
build\look.exe tools\out\look || goto :fail
echo All tests passed.
exit /b 0

:ci
build\uitests.exe
if errorlevel 1 echo NOTE: the window tests did not all pass on this machine. Not counted in ci mode.
echo Core tests passed and everything compiles.
exit /b 0

:fail
echo Tests failed.
exit /b 1
