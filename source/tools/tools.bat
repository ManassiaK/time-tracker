@echo off
rem Developer tools (never shipped). Run from the source folder:
rem   tools.bat shots [themes] [scales] [names]  PNGs of the main window, menus, glance, card, badge grid and every dialog
rem                                              defaults: light,dark  90  all   e.g. tools.bat shots dark 120 progress,grid
rem                                              with TIMETRACKER_SHOTS=narrow set: in the narrowest window
rem   tools.bat look [accept [names]]            compare those PNGs (light and dark at 90%, a fixed day) with the reference
rem                                              pictures in tools\out\look\base; diffs in tools\out\look\diff (test.bat runs it)
rem                                              accept: the current pictures become the reference, all or e.g. main,dlg-app
rem   tools.bat sim [years] [seeds] [families]   badge pacing: 5 simulated years per persona, a summary of what's off pace
rem                                              e.g. tools.bat sim 5 2 ctrl,alt   (prints those families' tiers and days)
rem   tools.bat glyphs [used ^| E700-E7FF ^| E715,E736]  a sheet of badge icons (default: every icon the badges use)
rem   tools.bat counts                           badge, family, secret, one-off, input and setup counts, per section
rem   tools.bat phone [folder]                   the phone view's shared fixtures, from made-up data: the feed's plain JSON, this
rem                                              program's own answers and QR codes; ..\phone\fixtures: the committed ones
rem   tools.bat video [ffmpeg.exe] [dark^|light]  a ~20 s demo video on made-up data: tools\out\video\TimeTracker-demo.mp4
rem                                              ffmpeg: the path given, else TIMETRACKER_FFMPEG, else the one on PATH; none: PNG frames
rem   tools.bat sign [key ^| backup file ^| restore file]  sign dist\version.txt as dist\version.sig with the release key (after
rem                                              build.bat); key: make or show the key; backup/restore: its private half
rem   tools.bat update [tag or commit]           install, "Update now" and remove for real, by stand-ins with other names: the
rem                                              user's copy is never touched. With a tag: what that version does with this update
rem   tools.bat icons [all ^| A,B ^| drop A,B ^| sheet]  fetch the well-known sites' icons (online, on this PC only) into
rem                                              assets\site-icons.bin, built into the exe; sheets to check in tools\out\icons
rem   tools.bat art [names]                      the badges' pictures: assets\badges\*.svg drawn by a headless Edge into
rem                                              assets\badge-art.bin (built into the exe); review sheets in tools\out\art
rem   tools.bat pepper [write]                   draw the spicy pepper (every size, in colour and as the medals' mask): sheets
rem                                              in tools\out\pepper; write: also assets\pepper.png, built into the exe
rem   tools.bat site                             the web page's pictures (..\site\img\dark and light), from the accepted ones in
rem                                              tools\out\look\base, and the setup with its real version; needs ffmpeg
rem Output goes to tools\out\<tool>\ (ignored by git). Fake data in temp folders only: never your real data.
setlocal
cd /d "%~dp0.."
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
set BIN=tools\out\bin
if not exist %BIN% mkdir %BIN%
set WF=/r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll
set RES=/resource:assets\site-icons.bin,TimeTracker.site-icons.bin /resource:assets\fonts\GoogleSansFlex-Regular.ttf,TimeTracker.font-regular.ttf /resource:assets\fonts\GoogleSansFlex-Medium.ttf,TimeTracker.font-medium.ttf /resource:assets\fonts\GoogleSansFlex-Bold.ttf,TimeTracker.font-bold.ttf
if exist assets\pepper.png set RES=%RES% /resource:assets\pepper.png,TimeTracker.pepper.png
if exist assets\badge-art.bin set RES=%RES% /resource:assets\badge-art.bin,TimeTracker.badge-art.bin
set HIDE=
set TOOL=%1
if "%TOOL%"=="" goto :usage
rem the rest of the line as typed (cmd would split "ctrl,alt" at the comma)
set "ARGS=%*"
call set "ARGS=%%ARGS:*%TOOL%=%%"

if /i "%TOOL%"=="shots"  goto :app
if /i "%TOOL%"=="glyphs" goto :app
if /i "%TOOL%"=="video"  goto :app
if /i "%TOOL%"=="pepper" goto :app
if /i "%TOOL%"=="art"    goto :app
if /i "%TOOL%"=="look"   goto :look
if /i "%TOOL%"=="update" goto :update
if /i "%TOOL%"=="site"   goto :site
if /i "%TOOL%"=="sim"    goto :core
if /i "%TOOL%"=="counts" goto :core
if /i "%TOOL%"=="phone"  goto :core
if /i "%TOOL%"=="sign"   goto :core
if /i "%TOOL%"=="icons"  goto :core
goto :usage

:app
"%CSC%" /nologo /target:library /out:%BIN%\app.dll %RES% %WF% src\*.cs || goto :fail
"%CSC%" /nologo /out:%BIN%\%TOOL%.exe /r:%BIN%\app.dll %WF% tools\%TOOL%.cs || goto :fail
"%CSC%" /nologo /out:%BIN%\run.exe tests\run.cs || goto :fail
set HIDE=1
goto :go

:look
rem look.cs renders with shots.cs, so they build together
"%CSC%" /nologo /target:library /out:%BIN%\app.dll %RES% %WF% src\*.cs || goto :fail
"%CSC%" /nologo /main:Look /out:%BIN%\look.exe /r:%BIN%\app.dll %WF% tools\look.cs tools\shots.cs || goto :fail
"%CSC%" /nologo /out:%BIN%\run.exe tests\run.cs || goto :fail
set HIDE=1
goto :go

:update
"%CSC%" /nologo /out:%BIN%\run.exe tests\run.cs || goto :fail
set HIDE=1

:core
rem phone.cs shares its made-up data with the tests
set MORE=
if /i "%TOOL%"=="phone" set MORE=tests\TestsPhoneData.cs
"%CSC%" /nologo /target:library /out:%BIN%\core.dll src\Model.cs src\Store*.cs src\Tracker.cs src\Service.cs src\Extract.cs src\Core*.cs || goto :fail
"%CSC%" /nologo /out:%BIN%\%TOOL%.exe /r:%BIN%\core.dll /r:System.Core.dll /r:System.Drawing.dll tools\%TOOL%.cs %MORE% || goto :fail

:go
if not exist tools\out\%TOOL% mkdir tools\out\%TOOL%
if /i "%TOOL%"=="video" call :ffmpeg
if defined HIDE goto :hidden
%BIN%\%TOOL%.exe tools\out\%TOOL% %ARGS% || goto :fail
exit /b 0

:hidden
rem the tools with windows run on a desktop that is never shown (tests\run.cs), never over the user's work
%BIN%\run.exe --one %BIN%\%TOOL%.exe tools\out\%TOOL% %ARGS% || goto :fail
exit /b 0

:ffmpeg
rem no ffmpeg.exe given: TIMETRACKER_FFMPEG, else ffmpeg.exe on PATH (winget's Gyan.FFmpeg puts it there)
echo %ARGS% | findstr /i "\.exe" >nul && exit /b 0
set "FF=%TIMETRACKER_FFMPEG%"
if not defined FF for %%p in (ffmpeg.exe) do set "FF=%%~$PATH:p"
if defined FF (set ARGS="%FF%" %ARGS%) else echo No ffmpeg.exe found: writing PNG frames. Install it (winget install Gyan.FFmpeg) or set TIMETRACKER_FFMPEG.
exit /b 0

:site
rem lossless WebP: under half a PNG's size, and every pixel the app drew
set ARGS=
call :ffmpeg
if not defined FF goto :fail
set TIMETRACKER_SHOTS=site
call "%~f0" shots dark,light 90 setup || goto :fail
for %%t in (dark light) do for %%n in (main main-expanded glance card dlg-trends dlg-rhythm dlg-games dlg-calls setup-install) do (
  set "FROM=tools\out\look\base"
  if %%n==setup-install set "FROM=tools\out\shots"
  call set "PIC=%%FROM%%\%%t-90\%%n.png"
  call "%FF%" -y -loglevel error -i "%%PIC%%" -c:v libwebp -lossless 1 -compression_level 6 -quality 100 "..\site\img\%%t\%%n.webp" || goto :fail
)
echo The web page has this version's pictures.
exit /b 0

:usage
echo Usage: tools.bat shots^|look^|site^|sim^|glyphs^|counts^|phone^|video^|sign^|update^|icons^|pepper^|art [args]   (see the top of tools\tools.bat)
exit /b 1

:fail
echo Tool failed.
exit /b 1
