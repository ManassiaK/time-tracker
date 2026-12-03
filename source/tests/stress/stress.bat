@echo off
rem Stress test: builds build\stress\stress.exe from src\*.cs and runs it.
rem Usage (from source\): tests\stress\stress.bat [volume [years] | conc | edges | long | all]
rem "long" simulates a week of ticks and takes several minutes. Uses temp dirs only; delete build\ afterwards.
setlocal
cd /d "%~dp0..\.."
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist build\stress mkdir build\stress
"%CSC%" /nologo /target:library /nowarn:108 /optimize+ /out:build\stress\app.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll src\*.cs || exit /b 1
"%CSC%" /nologo /optimize+ /out:build\stress\stress.exe /r:build\stress\app.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll tests\stress\Stress.cs || exit /b 1
build\stress\stress.exe %*
exit /b %ERRORLEVEL%
