using System.Reflection;
using System.Runtime.InteropServices;

[assembly: AssemblyTitle("Time Tracker")]
[assembly: AssemblyProduct("Time Tracker")]
[assembly: AssemblyDescription("Tracks how long each program is in the foreground.")]
// The version is the date of the change: year.month.day (a second release that day adds .2, .3...).
// Bump all three lines together and add an entry to CHANGELOG.md.
[assembly: AssemblyVersion("2026.12.20.6")]
[assembly: AssemblyFileVersion("2026.12.20.6")]
[assembly: AssemblyInformationalVersion("2026.12.20.6")]
[assembly: ComVisible(false)]
// Windows libraries (dwmapi, uxtheme, shcore, xinput...) load from System32 only, never from the folder the exe is in:
// a look-alike DLL dropped next to a downloaded setup file must not run.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
