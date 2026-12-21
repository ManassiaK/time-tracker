#!/bin/sh
# Builds TimeTracker.exe with Mono's C# compiler (targets the .NET Framework 4 reference assemblies,
# so the result runs on stock Windows with no installs) and runs the unit tests.
set -e
cd "$(dirname "$0")"
REF=/usr/lib/mono/4.8-api
FW="-nostdlib -r:$REF/mscorlib.dll -r:$REF/System.dll -r:$REF/System.Core.dll"
mkdir -p build dist

# 1. core logic + tests (run on any OS with mono)
mcs -nologo -langversion:5 -target:library -out:build/core.dll $FW src/Model.cs src/Store*.cs src/Tracker.cs src/Service.cs src/Extract.cs src/Core*.cs
mcs -nologo -langversion:5 -out:build/tests.exe -r:build/core.dll tests/Tests*.cs
(cd build && mono tests.exe)

# 2. the Windows app
[ -f assets/app.res ] || python3 assets/make_assets.py
mcs -nologo -langversion:5 -target:winexe -optimize+ -debug- -win32res:assets/app.res -resource:assets/site-icons.bin,TimeTracker.site-icons.bin -resource:assets/pepper.png,TimeTracker.pepper.png -resource:assets/badge-art.bin,TimeTracker.badge-art.bin -resource:assets/fonts/GoogleSansFlex-Regular.ttf,TimeTracker.font-regular.ttf -resource:assets/fonts/GoogleSansFlex-Medium.ttf,TimeTracker.font-medium.ttf -resource:assets/fonts/GoogleSansFlex-Bold.ttf,TimeTracker.font-bold.ttf -out:dist/TimeTracker.exe \
    $FW -r:$REF/System.Drawing.dll -r:$REF/System.Windows.Forms.dll src/*.cs
echo "built dist/TimeTracker.exe ($(wc -c < dist/TimeTracker.exe) bytes)"
