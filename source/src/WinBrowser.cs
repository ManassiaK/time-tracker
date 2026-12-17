using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace TimeTracker
{
    /// <summary>
    /// What a Chrome-like browser (Chrome, Edge, Brave...) says about its own window through Windows' accessibility interface
    /// (UI Automation), where the window title is not enough: Chrome leaves "(Incognito)" out of the title, but the window's
    /// accessible name still has it. Needs no extension and changes nothing in the browser.
    /// Only the browser's own bars are looked at, never the page: asking the page for anything switches on Chrome's
    /// accessibility support for web pages, which makes it slower.
    /// The questions go to a worker thread, because a browser that hangs can hold an answer up for seconds and the tracker
    /// must never wait that long (Tracker.MaxGap).
    /// </summary>
    public static class WinBrowser
    {
        public const int WaitMs = 250;        // what one look may cost the tracker thread; finding a new window takes ~40 ms, a known one ~1
        const int Tries = 3;                  // looks at a window without the browser's frame before it counts as "not a browser window"
        const int MaxWindows = 32;

        // ------------------------------------------------------------ UI Automation, by hand (no extra references); only the members up to the last one used
        [ComImport, Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IUIAutomation
        {
            void CompareElements(); void CompareRuntimeIds(); void GetRootElement();
            IUIAutomationElement ElementFromHandle(IntPtr hwnd);
            void ElementFromPoint(); void GetFocusedElement(); void GetRootElementBuildCache(); void ElementFromHandleBuildCache();
            void ElementFromPointBuildCache(); void GetFocusedElementBuildCache(); void CreateTreeWalker();
            IUIAutomationTreeWalker ControlViewWalker { get; }
        }

        [ComImport, Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IUIAutomationElement
        {
            void SetFocus(); void GetRuntimeId(); void FindFirst(); void FindAll(); void FindFirstBuildCache(); void FindAllBuildCache(); void BuildUpdatedCache();
            [return: MarshalAs(UnmanagedType.Struct)] object GetCurrentPropertyValue(int id);
        }

        [ComImport, Guid("4042c624-389c-4afc-a630-9df854a541fc"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IUIAutomationTreeWalker
        {
            void GetParentElement();
            IUIAutomationElement GetFirstChildElement(IUIAutomationElement e);
            void GetLastChildElement();
            IUIAutomationElement GetNextSiblingElement(IUIAutomationElement e);
        }

        [ComImport, Guid("ff48dba4-60ef-4201-aa87-54103eef594e")] class CUIAutomation { }

        const int NameProperty = 30005, ClassNameProperty = 30012;

        // ------------------------------------------------------------ asking (tracker thread)
        sealed class Question { public IntPtr Window; public bool Done; public bool? Private; }

        static readonly object Gate = new object();
        static readonly Dictionary<IntPtr, bool> Known = new Dictionary<IntPtr, bool>();   // the last answer per window, for when the browser is too busy to say
        static Question _question;   // what the worker is on
        static Thread _worker;
        static volatile bool _off;   // no UI Automation on this PC

        /// <summary>Is this browser window private (Incognito, InPrivate)? A window that can't say yet counts as private:
        /// its pages are left out until it is known not to be. A window title that says so needs no question
        /// (<see cref="Extract.IsPrivateWindow"/>).</summary>
        public static bool IsPrivate(IntPtr hwnd)
        {
            if (_off) return false;
            bool known;
            lock (Gate)
            {
                if (_question == null)   // else the worker still waits for a browser that hangs
                {
                    if (_worker == null)
                    {
                        _worker = new Thread(Work) { Name = "browser", IsBackground = true };
                        _worker.SetApartmentState(ApartmentState.MTA);
                        _worker.Start();
                    }
                    var q = _question = new Question { Window = hwnd };
                    Monitor.PulseAll(Gate);
                    int until = Environment.TickCount + WaitMs, left;
                    while (!q.Done && (left = until - Environment.TickCount) > 0) Monitor.Wait(Gate, left);
                    if (q.Done && q.Private != null)
                    {
                        if (Known.Count >= MaxWindows) Known.Clear();
                        Known[hwnd] = q.Private.Value;
                        return q.Private.Value;
                    }
                }
                return !_off && (!Known.TryGetValue(hwnd, out known) || known);
            }
        }

        // ------------------------------------------------------------ answering (worker thread)
        sealed class Window { public IUIAutomationElement Frame; public int Misses; }

        static void Work()
        {
            IUIAutomation ui = null;
            IUIAutomationTreeWalker walk = null;
            try { ui = (IUIAutomation)new CUIAutomation(); walk = ui.ControlViewWalker; }
            catch (Exception ex) { _off = true; Log.Error("no UI Automation: private windows are told by their title only", ex); }
            var windows = new Dictionary<IntPtr, Window>();
            while (true)
            {
                Question q;
                lock (Gate)
                {
                    while (_question == null) Monitor.Wait(Gate);
                    q = _question;
                }
                bool? answer = null;
                try { if (!_off) answer = Ask(ui, walk, windows, q.Window); }
                catch (COMException) { windows.Remove(q.Window); }            // the window closed or was rebuilt: look again next time
                catch (Exception ex) { windows.Remove(q.Window); LogOnce(ex); }
                lock (Gate) { q.Private = answer; q.Done = true; _question = null; Monitor.PulseAll(Gate); }
            }
        }

        static bool? Ask(IUIAutomation ui, IUIAutomationTreeWalker walk, Dictionary<IntPtr, Window> windows, IntPtr hwnd)
        {
            Window w;
            if (!windows.TryGetValue(hwnd, out w))
            {
                if (windows.Count >= MaxWindows) windows.Clear();
                windows[hwnd] = w = new Window();
            }
            if (w.Frame == null)
            {
                w.Frame = Child(walk, ui.ElementFromHandle(hwnd), "BrowserRootView");
                // another kind of window (a pop-up, a browser built differently): after a few looks the title has the last word
                if (w.Frame == null) return ++w.Misses >= Tries ? false : (bool?)null;
            }
            string name = w.Frame.GetCurrentPropertyValue(NameProperty) as string;
            if (string.IsNullOrEmpty(name)) { windows.Remove(hwnd); return null; }
            return Extract.IsPrivateName(name);
        }

        static IUIAutomationElement Child(IUIAutomationTreeWalker walk, IUIAutomationElement parent, string className)
        {
            if (parent == null) return null;
            for (IUIAutomationElement c = walk.GetFirstChildElement(parent); c != null; c = walk.GetNextSiblingElement(c))
                if ((c.GetCurrentPropertyValue(ClassNameProperty) as string) == className) return c;
            return null;
        }

        static string _lastError;
        static void LogOnce(Exception ex)
        {
            string what = ex.GetType().Name + ex.Message;
            if (what != _lastError) Log.Error("reading a browser window failed", ex);
            _lastError = what;
        }
    }
}
