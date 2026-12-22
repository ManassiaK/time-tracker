using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Threading;

namespace TimeTracker
{
    /// <summary>What the setup asks of Windows: shortcuts, the Recycle Bin, and being open only once.</summary>
    public static class WinShell
    {
        // ------------------------------------------------------------ shortcuts
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        class ShellLink { }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        interface IShellLinkW   // every method in Windows' order, used or not
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int size, IntPtr find, uint flags);
            void GetIDList(out IntPtr list);
            void SetIDList(IntPtr list);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int size);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int size);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int size);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
            void GetHotkey(out short key);
            void SetHotkey(short key);
            void GetShowCmd(out int show);
            void SetShowCmd(int show);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int size, out int index);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string file, int index);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
            void Resolve(IntPtr hwnd, uint flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
        }

        /// <summary>Writes a .lnk. Through Windows' own shell, not the Windows Script Host object: that one can be switched off, and it
        /// can't write names outside the PC's code page (a user folder in another script).</summary>
        public static void MakeShortcut(string link, string target, string workDir, string description)
        {
            var o = new ShellLink();
            try
            {
                var l = (IShellLinkW)o;
                l.SetPath(target);
                l.SetWorkingDirectory(workDir);
                l.SetDescription(description);
                ((IPersistFile)o).Save(link, true);
            }
            finally { Marshal.FinalReleaseComObject(o); }
        }

        /// <summary>Where a .lnk points to.</summary>
        public static string ShortcutTarget(string link)
        {
            var o = new ShellLink();
            try
            {
                ((IPersistFile)o).Load(link, 0);
                var sb = new StringBuilder(1000);
                ((IShellLinkW)o).GetPath(sb, sb.Capacity, IntPtr.Zero, 0);
                return sb.ToString();
            }
            finally { Marshal.FinalReleaseComObject(o); }
        }

        // ------------------------------------------------------------ Recycle Bin
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FileOp
        {
            public IntPtr Hwnd;
            public uint What;
            public string From, To;
            public ushort Flags;
            public int Aborted;
            public IntPtr Names;
            public string Title;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperationW(ref FileOp op);

        /// <summary>Moves a folder to the Recycle Bin. Where that can't hold it (switched off, too big for it), Windows asks before
        /// deleting it for good. True when the folder is gone.</summary>
        public static bool Recycle(string dir)
        {
            var op = new FileOp { What = 3, From = Path.GetFullPath(dir) + "\0", Flags = 0x0040 | 0x0010 | 0x0004 | 0x4000 };   // FO_DELETE; ALLOWUNDO, NOCONFIRMATION, SILENT, WANTNUKEWARNING
            int code = SHFileOperationW(ref op);
            if (Directory.Exists(dir)) { Log.Info("the Recycle Bin did not take the data folder (" + code.ToString(Fmt.Inv) + ")"); return false; }
            return true;
        }

        // ------------------------------------------------------------ one setup at a time
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowW(string cls, string title);
#pragma warning disable 414   // held only to keep it for the life of the process
        static Mutex _setup;
#pragma warning restore 414

        /// <summary>True for the first setup window on this desktop. A second one brings the first forward instead: two of them would
        /// copy over each other.</summary>
        public static bool OnlySetup(string title)
        {
            bool created = true;
            try { _setup = new Mutex(true, @"Local\TimeTrackerNative.Setup", out created); }
            catch (UnauthorizedAccessException) { created = false; }   // the other one runs as administrator
            if (created) return true;
            IntPtr other = FindWindowW(null, title);
            if (other != IntPtr.Zero) WinPlatform.BringToForeground(other);
            return false;
        }
    }
}
