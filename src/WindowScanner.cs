using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace WindowFix
{
    public class MonitorInfo
    {
        public IntPtr Handle;
        public string Device = "";
        public RECT MonitorRect;
        public RECT WorkRect;
        public bool Primary;
        public int Index;

        public string Label
        {
            get
            {
                return (Primary ? L.T("Primary ", "主屏 ") : L.T("Secondary ", "副屏 ")) + Device + "  " + WorkRect.ToString();
            }
        }
    }

    public class WindowInfo
    {
        public IntPtr Hwnd;
        public uint Pid;
        public string Process = "";
        public string Title = "";
        public string Class = "";
        public RECT Rect;
        public bool Zoomed;      // maximized
        public bool CanResize;   // has WS_THICKFRAME
        public MonitorInfo Monitor;

        public string Describe()
        {
            return Process + ".exe  " + L.T("\"", "「") + Title + L.T("\"", "」") + "  " + Rect.ToString()
                + (Zoomed ? L.T("  [maximized]", "  [最大化]") : "");
        }
    }

    public static class WindowScanner
    {
        private static readonly string[] BadClasses = new string[]
        {
            "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
            "Windows.UI.Core.CoreWindow", "ApplicationManager_DesktopShellWindow",
            "MultitaskingViewFrame", "ForegroundStaging", "TaskListThumbnailWnd",
            "XamlExplorerHostIslandWindow", "EdgeUiInputTopWndClass",
            "Windows.Internal.Shell.TabProxyWindow", "NotifyIconOverflowWindow",
            "TopLevelWindowForOverflowXamlIsland", "ToolTips_Class32",
            "SysShadow", "TaskManagerWindow"
        };

        public static string AppProcessName
        {
            get
            {
                try { return Process.GetCurrentProcess().ProcessName; }
                catch (Exception) { return "WindowFix"; }
            }
        }

        public static List<MonitorInfo> GetMonitors()
        {
            List<MonitorInfo> list = new List<MonitorInfo>();
            try
            {
                Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero,
                    delegate(IntPtr hMon, IntPtr hdc, ref RECT rc, IntPtr data)
                    {
                        MONITORINFOEX mi = new MONITORINFOEX();
                        mi.cbSize = Marshal.SizeOf(typeof(MONITORINFOEX));
                        if (Native.GetMonitorInfo(hMon, ref mi))
                        {
                            MonitorInfo info = new MonitorInfo();
                            info.Handle = hMon;
                            info.Device = mi.szDevice == null ? "" : mi.szDevice.Trim();
                            info.MonitorRect = mi.rcMonitor;
                            info.WorkRect = mi.rcWork;
                            info.Primary = (mi.dwFlags & 1) != 0;
                            info.Index = list.Count;
                            list.Add(info);
                        }
                        return true;
                    }, IntPtr.Zero);
            }
            catch (Exception) { }
            return list;
        }

        public static MonitorInfo Primary(List<MonitorInfo> monitors)
        {
            if (monitors == null || monitors.Count == 0) return null;
            for (int i = 0; i < monitors.Count; i++)
                if (monitors[i].Primary) return monitors[i];
            return monitors[0];
        }

        public static MonitorInfo FindByDevice(List<MonitorInfo> monitors, string device)
        {
            if (monitors != null && monitors.Count > 0 && !string.IsNullOrEmpty(device))
            {
                for (int i = 0; i < monitors.Count; i++)
                {
                    if (string.Equals(monitors[i].Device, device, StringComparison.OrdinalIgnoreCase))
                        return monitors[i];
                }
                return Primary(monitors);
            }
            return Primary(monitors);
        }

        public static RECT Union(IList<RECT> rects)
        {
            if (rects == null || rects.Count == 0) return new RECT(0, 0, 0, 0);
            RECT u = rects[0];
            for (int i = 1; i < rects.Count; i++)
            {
                RECT r = rects[i];
                if (r.Left < u.Left) u.Left = r.Left;
                if (r.Top < u.Top) u.Top = r.Top;
                if (r.Right > u.Right) u.Right = r.Right;
                if (r.Bottom > u.Bottom) u.Bottom = r.Bottom;
            }
            return u;
        }

        public static RECT VirtualWorkBounds(List<MonitorInfo> monitors)
        {
            List<RECT> list = new List<RECT>();
            if (monitors != null)
                for (int i = 0; i < monitors.Count; i++) list.Add(monitors[i].WorkRect);
            return Union(list);
        }

        public static MonitorInfo MonitorForWindow(IntPtr hwnd, RECT rect, List<MonitorInfo> monitors)
        {
            if (monitors == null || monitors.Count == 0) return null;
            IntPtr h = Native.MonitorFromWindow(hwnd, Native.MONITOR_DEFAULTTONEAREST);
            for (int i = 0; i < monitors.Count; i++)
                if (monitors[i].Handle == h) return monitors[i];
            RECT r = rect;
            h = Native.MonitorFromRect(ref r, Native.MONITOR_DEFAULTTONEAREST);
            for (int i = 0; i < monitors.Count; i++)
                if (monitors[i].Handle == h) return monitors[i];
            return Primary(monitors);
        }

        /// <summary>Enumerate eligible top-level windows in z-order (top first).</summary>
        public static List<WindowInfo> Scan(List<MonitorInfo> monitors, bool includeSelf)
        {
            List<WindowInfo> result = new List<WindowInfo>();
            uint selfPid = 0;
            string selfProc = AppProcessName;
            try { selfPid = (uint)Process.GetCurrentProcess().Id; }
            catch (Exception) { }
            Dictionary<uint, string> nameCache = new Dictionary<uint, string>();

            Native.EnumWindowsProc cb = delegate(IntPtr h, IntPtr lParam)
            {
                try
                {
                    if (!Native.IsWindowVisible(h)) return true;
                    if (Native.GetWindowTextLength(h) <= 0) return true;
                    if (Native.GetWindow(h, Native.GW_OWNER) != IntPtr.Zero) return true;

                    uint pid;
                    Native.GetWindowThreadProcessId(h, out pid);
                    if (!includeSelf && pid == selfPid) return true;

                    string pname = ProcName(pid, nameCache);
                    if (pname.Length == 0) return true;
                    if (!includeSelf && pname.Equals(selfProc, StringComparison.OrdinalIgnoreCase)) return true;

                    uint ex = Native.GetExStyle(h);
                    if ((ex & Native.WS_EX_TOOLWINDOW) != 0) return true;
                    if ((ex & Native.WS_EX_NOACTIVATE) != 0) return true;

                    if (IsCloaked(h)) return true;

                    string cls = ClassName(h);
                    for (int i = 0; i < BadClasses.Length; i++)
                        if (string.Equals(cls, BadClasses[i], StringComparison.OrdinalIgnoreCase)) return true;

                    uint style = Native.GetStyle(h);
                    bool hasCaption = (style & Native.WS_CAPTION) == Native.WS_CAPTION;
                    bool resizable = (style & Native.WS_THICKFRAME) != 0;
                    if (!hasCaption && !resizable) return true;

                    RECT r;
                    if (!Native.GetWindowRect(h, out r)) return true;
                    if (r.Width < 40 || r.Height < 30) return true;
                    if (r.Width > 20000 || r.Height > 20000) return true;
                    if (Native.IsIconic(h)) return true;

                    WindowInfo wi = new WindowInfo();
                    wi.Hwnd = h;
                    wi.Pid = pid;
                    wi.Process = pname;
                    wi.Title = SafeTitle(h);
                    wi.Class = cls;
                    wi.Rect = r;
                    wi.Zoomed = Native.IsZoomed(h);
                    wi.CanResize = resizable;
                    wi.Monitor = MonitorForWindow(h, r, monitors);
                    result.Add(wi);
                }
                catch (Exception) { }
                return true;
            };

            try { Native.EnumWindows(cb, IntPtr.Zero); }
            catch (Exception) { }
            return result;
        }

        public static RECT NormalRect(IntPtr hwnd, RECT fallback)
        {
            try
            {
                WINDOWPLACEMENT wp = new WINDOWPLACEMENT();
                wp.length = Marshal.SizeOf(typeof(WINDOWPLACEMENT));
                if (Native.GetWindowPlacement(hwnd, ref wp))
                {
                    RECT r = wp.rcNormalPosition;
                    if (!r.IsEmpty) return r;
                }
            }
            catch (Exception) { }
            return fallback;
        }

        private static bool IsCloaked(IntPtr h)
        {
            try
            {
                int cloaked;
                if (Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0)
                    return cloaked != 0;
            }
            catch (Exception) { }
            return false;
        }

        private static string ProcName(uint pid, Dictionary<uint, string> cache)
        {
            if (pid == 0) return "";
            string name;
            if (cache.TryGetValue(pid, out name)) return name;
            try
            {
                Process p = Process.GetProcessById((int)pid);
                name = p.ProcessName;
            }
            catch (Exception) { name = ""; }
            cache[pid] = name;
            return name;
        }

        private static string SafeTitle(IntPtr h)
        {
            int len = Native.GetWindowTextLength(h);
            if (len <= 0) return "";
            try
            {
                StringBuilder sb = new StringBuilder(len + 2);
                Native.GetWindowText(h, sb, sb.Capacity);
                return sb.ToString().Trim();
            }
            catch (Exception) { return ""; }
        }

        private static string ClassName(IntPtr h)
        {
            try
            {
                StringBuilder sb = new StringBuilder(256);
                Native.GetClassName(h, sb, sb.Capacity);
                return sb.ToString();
            }
            catch (Exception) { return ""; }
        }
    }
}
