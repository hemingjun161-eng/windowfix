using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace WindowFix
{
    public class FitReport
    {
        public int Changed;
        public int Failed;
        public int Scanned;
        public int Skipped;
        public List<string> Lines = new List<string>();
    }

    public class RestoreReport
    {
        public int Changed;
        public int Failed;
        public int Missing;
        public List<string> Lines = new List<string>();
    }

    public static class Ops
    {
        // ------------------------------------------------------------------
        // geometry helpers
        // ------------------------------------------------------------------
        public static long IntersectArea(RECT a, RECT b)
        {
            int l = Math.Max(a.Left, b.Left);
            int t = Math.Max(a.Top, b.Top);
            int r = Math.Min(a.Right, b.Right);
            int bo = Math.Min(a.Bottom, b.Bottom);
            if (r <= l || bo <= t) return 0;
            return (long)(r - l) * (bo - t);
        }

        public static int ClampInt(int v, int min, int max)
        {
            if (max < min) return min;
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        /// <summary>Resize/move a rectangle so that it sits inside bounds (as far as possible).</summary>
        public static RECT ClampRect(RECT rect, RECT bounds)
        {
            int w = Math.Min(rect.Width, bounds.Width);
            int h = Math.Min(rect.Height, bounds.Height);
            if (w < 120) w = Math.Min(120, bounds.Width);
            if (h < 90) h = Math.Min(90, bounds.Height);
            int l = ClampInt(rect.Left, bounds.Left, bounds.Right - w);
            int t = ClampInt(rect.Top, bounds.Top, bounds.Bottom - h);
            return new RECT(l, t, l + w, t + h);
        }

        /// <summary>Map a rectangle from one monitor work area onto another one (proportional scaling).</summary>
        public static RECT ScaleRect(RECT rect, RECT savedWork, RECT curWork)
        {
            if (savedWork.Width <= 0 || savedWork.Height <= 0) return rect;
            double sx = (double)curWork.Width / savedWork.Width;
            double sy = (double)curWork.Height / savedWork.Height;
            int l = curWork.Left + (int)Math.Round((rect.Left - savedWork.Left) * sx);
            int t = curWork.Top + (int)Math.Round((rect.Top - savedWork.Top) * sy);
            int w = (int)Math.Round(rect.Width * sx);
            int h = (int)Math.Round(rect.Height * sy);
            if (w < 120) w = 120;
            if (h < 90) h = 90;
            return new RECT(l, t, l + w, t + h);
        }

        public static bool CoversWorkArea(RECT rect, RECT work, int thresholdPercent)
        {
            long area = (long)work.Width * work.Height;
            if (area <= 0) return false;
            long inter = IntersectArea(rect, work);
            return inter * 100 >= area * thresholdPercent;
        }

        public static bool SameRect(RECT a, RECT b)
        {
            return Math.Abs(a.Left - b.Left) <= 1
                && Math.Abs(a.Top - b.Top) <= 1
                && Math.Abs(a.Width - b.Width) <= 1
                && Math.Abs(a.Height - b.Height) <= 1;
        }

        // ------------------------------------------------------------------
        // filters
        // ------------------------------------------------------------------
        public static bool IsExplorer(WindowInfo w)
        {
            return w.Process.Equals("explorer", StringComparison.OrdinalIgnoreCase);
        }

        public static bool PassesFilter(WindowInfo w, AppConfig cfg, string[] excludes)
        {
            if (cfg.OnlyExplorer && !IsExplorer(w)) return false;
            if (excludes != null)
            {
                for (int i = 0; i < excludes.Length; i++)
                {
                    if (excludes[i].Length > 0 &&
                        w.Process.IndexOf(excludes[i], StringComparison.OrdinalIgnoreCase) >= 0)
                        return false;
                }
            }
            return true;
        }

        /// <summary>Monitors that this window really occupies (more than 15% of its area on each).</summary>
        public static List<MonitorInfo> TouchedMonitors(WindowInfo w, List<MonitorInfo> monitors)
        {
            List<MonitorInfo> touched = new List<MonitorInfo>();
            if (monitors == null) return touched;
            long windowArea = (long)Math.Max(1, w.Rect.Width) * Math.Max(1, w.Rect.Height);
            for (int i = 0; i < monitors.Count; i++)
            {
                long a = IntersectArea(w.Rect, monitors[i].MonitorRect);
                if (a > 0 && a * 100 >= windowArea * 15) touched.Add(monitors[i]);
            }
            if (touched.Count == 0 && w.Monitor != null) touched.Add(w.Monitor);
            return touched;
        }

        // ------------------------------------------------------------------
        // FIT: clamp every window into the current work area, snap "almost full" ones
        // ------------------------------------------------------------------
        public static FitReport Fit(List<WindowInfo> windows, List<MonitorInfo> monitors, AppConfig cfg, bool dryRun, IntPtr onlyHwnd)
        {
            FitReport rep = new FitReport();
            string[] excludes = cfg.ExcludeList();
            RECT virtualBounds = WindowScanner.VirtualWorkBounds(monitors);
            string prefix = dryRun ? L.T("[dry run]", "[演练]") : L.T("[fit]", "[贴合]");

            for (int i = 0; i < windows.Count; i++)
            {
                WindowInfo w = windows[i];
                if (onlyHwnd != IntPtr.Zero && w.Hwnd != onlyHwnd) continue;
                rep.Scanned++;
                if (!PassesFilter(w, cfg, excludes)) { rep.Skipped++; continue; }
                if (w.Zoomed) continue;                       // already fills one monitor
                if (w.Rect.IsEmpty) continue;
                if (!Native.IsWindow(w.Hwnd)) continue;

                List<MonitorInfo> touched = TouchedMonitors(w, monitors);
                bool spanning = touched.Count > 1;
                RECT bounds;
                string reason = "";

                RECT target = w.Rect;

                if (spanning)
                {
                    // a window deliberately spread over several monitors: only nudge it back on screen
                    List<RECT> rects = new List<RECT>();
                    for (int k = 0; k < touched.Count; k++) rects.Add(touched[k].WorkRect);
                    bounds = WindowScanner.Union(rects);
                    int x = ClampInt(target.Left, bounds.Left, bounds.Right - target.Width);
                    int y = ClampInt(target.Top, bounds.Top, bounds.Bottom - target.Height);
                    if (x != target.Left || y != target.Top)
                    {
                        target = new RECT(x, y, x + target.Width, y + target.Height);
                        reason = L.T("moved on screen", "移回屏幕");
                    }
                }
                else
                {
                    MonitorInfo mon = touched.Count > 0 ? touched[0] : w.Monitor;
                    if (mon == null) { rep.Skipped++; continue; }
                    bounds = mon.WorkRect;
                    if (bounds.Width <= 0 || bounds.Height <= 0) { rep.Skipped++; continue; }

                    int x = target.Left, y = target.Top, cw = target.Width, ch = target.Height;
                    if (cw > bounds.Width) cw = bounds.Width;
                    if (ch > bounds.Height) ch = bounds.Height;
                    x = ClampInt(x, bounds.Left, bounds.Right - cw);
                    y = ClampInt(y, bounds.Top, bounds.Bottom - ch);
                    target = new RECT(x, y, x + cw, y + ch);
                    if (cw != w.Rect.Width || ch != w.Rect.Height) reason = L.T("shrunk to fit", "缩放到屏幕内");
                    else if (x != w.Rect.Left || y != w.Rect.Top) reason = L.T("moved on screen", "移回屏幕内");

                    if (cfg.SnapEnabled && w.CanResize && CoversWorkArea(target, bounds, cfg.SnapThreshold))
                    {
                        if (!SameRect(target, bounds))
                        {
                            target = bounds;
                            reason = L.T("snapped to full screen", "贴合满屏");
                        }
                    }
                }

                if (SameRect(target, w.Rect)) continue;

                string line = string.Format(L.T("{0} {1}.exe \"{2}\" {3} -> {4}{5}",
                        "{0} {1}.exe 「{2}」 {3} -> {4}{5}"),
                    prefix, w.Process, w.Title, w.Rect, target,
                    reason.Length > 0 ? "  <" + reason + ">" : "");

                if (dryRun)
                {
                    rep.Changed++;
                    rep.Lines.Add(line);
                    continue;
                }

                bool ok = Native.SetWindowPos(w.Hwnd, IntPtr.Zero,
                    target.Left, target.Top, target.Width, target.Height,
                    Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);

                if (ok)
                {
                    rep.Changed++;
                    rep.Lines.Add(line);
                }
                else
                {
                    rep.Failed++;
                    int err = Marshal.GetLastWin32Error();
                    rep.Lines.Add(string.Format(L.T("[failed] {0}.exe \"{1}\" cannot be adjusted (error {2}){3}",
                            "[失败] {0}.exe 「{1}」 无法调整（错误 {2}）{3}"),
                        w.Process, w.Title, err,
                        err == 5 ? L.T(" — access denied: the program runs as administrator", "，权限不足：该程序以管理员身份运行") : ""));
                }
            }

            if (rep.Changed == 0 && rep.Failed == 0)
                rep.Lines.Add(prefix + " " + L.T("All windows already fit, nothing to do.", "所有窗口已经合适，无需调整。"));
            return rep;
        }

        // ------------------------------------------------------------------
        // RESTORE: put windows back to a saved layout (scaled to the current resolution)
        // ------------------------------------------------------------------
        public static RestoreReport Restore(List<WindowInfo> windows, List<LayoutEntry> entries, List<MonitorInfo> monitors, AppConfig cfg, bool dryRun, IntPtr onlyHwnd)
        {
            RestoreReport rep = new RestoreReport();
            string[] excludes = cfg.ExcludeList();
            string prefix = dryRun ? L.T("[dry run]", "[演练]") : L.T("[restore]", "[还原]");

            List<WindowInfo> candidates = new List<WindowInfo>();
            for (int i = 0; i < windows.Count; i++)
            {
                WindowInfo w = windows[i];
                if (onlyHwnd != IntPtr.Zero && w.Hwnd != onlyHwnd) continue;
                if (!PassesFilter(w, cfg, excludes)) continue;
                if (!Native.IsWindow(w.Hwnd)) continue;
                candidates.Add(w);
            }

            HashSet<IntPtr> used = new HashSet<IntPtr>();
            for (int i = 0; i < entries.Count; i++)
            {
                LayoutEntry e = entries[i];
                WindowInfo w = Match(e, candidates, used);
                if (w == null)
                {
                    rep.Missing++;
                    rep.Lines.Add(L.T("[skip] ", "[跳过] ") + L.T("no matching window: ", "没有找到对应的窗口：") + e.Describe());
                    continue;
                }
                used.Add(w.Hwnd);

                MonitorInfo mon = WindowScanner.FindByDevice(monitors, e.MonitorDevice);
                if (mon == null) { rep.Missing++; continue; }
                RECT curWork = mon.WorkRect;

                // a maximized window that is already maximized on the expected monitor
                // is correct regardless of the resolution -> leave it alone (no flicker)
                if (e.Maximized && Native.IsZoomed(w.Hwnd)
                    && w.Monitor != null && w.Monitor.Handle == mon.Handle)
                    continue;

                RECT savedWork = e.SavedWork;
                RECT target;
                if (savedWork.Width <= 0 || savedWork.Height <= 0)
                    target = ClampRect(e.Rect, curWork);
                else
                    target = ClampRect(ScaleRect(e.Rect, savedWork, curWork), curWork);

                string reason = "";
                if (e.Full && cfg.SnapEnabled && w.CanResize)
                {
                    if (!SameRect(target, curWork))
                    {
                        target = curWork;
                        reason = L.T("full screen", "满屏");
                    }
                }

                bool needRestoreState = Native.IsZoomed(w.Hwnd);
                bool sizeDiffers = !SameRect(w.Rect, target);

                if (!needRestoreState && !sizeDiffers && !e.Maximized)
                    continue; // already where it belongs

                string line = string.Format(L.T("{0} {1}.exe \"{2}\" {3} -> {4}{5}{6}",
                        "{0} {1}.exe 「{2}」 {3} -> {4}{5}{6}"),
                    prefix, w.Process, w.Title, w.Rect, target,
                    e.Maximized ? L.T("  [maximized]", "  [最大化]") : "",
                    reason.Length > 0 ? "  <" + reason + ">" : "");

                if (dryRun)
                {
                    rep.Changed++;
                    rep.Lines.Add(line);
                    continue;
                }

                if (needRestoreState)
                    Native.ShowWindow(w.Hwnd, Native.SW_RESTORE);

                bool ok = Native.SetWindowPos(w.Hwnd, IntPtr.Zero,
                    target.Left, target.Top, target.Width, target.Height,
                    Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);

                if (e.Maximized)
                    Native.ShowWindow(w.Hwnd, Native.SW_SHOWMAXIMIZED);

                if (ok)
                {
                    rep.Changed++;
                    rep.Lines.Add(line);
                }
                else
                {
                    rep.Failed++;
                    int err = Marshal.GetLastWin32Error();
                    rep.Lines.Add(string.Format(L.T("[failed] {0}.exe \"{1}\" cannot be adjusted (error {2}){3}",
                            "[失败] {0}.exe 「{1}」 无法调整（错误 {2}）{3}"),
                        w.Process, w.Title, err,
                        err == 5 ? L.T(" — access denied: the program runs as administrator", "，权限不足：该程序以管理员身份运行") : ""));
                }
            }

            if (rep.Changed == 0 && rep.Failed == 0 && rep.Missing == 0)
                rep.Lines.Add(prefix + " " + L.T("Windows already match the saved layout, nothing to do.", "窗口已经和保存的布局一致，无需调整。"));
            return rep;
        }

        private static WindowInfo Match(LayoutEntry e, List<WindowInfo> candidates, HashSet<IntPtr> used)
        {
            // 1) same process + class + title
            for (int i = 0; i < candidates.Count; i++)
            {
                WindowInfo w = candidates[i];
                if (used.Contains(w.Hwnd)) continue;
                if (w.Process.Equals(e.Process, StringComparison.OrdinalIgnoreCase)
                    && w.Class.Equals(e.Class, StringComparison.OrdinalIgnoreCase)
                    && w.Title.Equals(e.Title, StringComparison.Ordinal))
                    return w;
            }
            // 2) same process + class
            for (int i = 0; i < candidates.Count; i++)
            {
                WindowInfo w = candidates[i];
                if (used.Contains(w.Hwnd)) continue;
                if (w.Process.Equals(e.Process, StringComparison.OrdinalIgnoreCase)
                    && w.Class.Equals(e.Class, StringComparison.OrdinalIgnoreCase))
                    return w;
            }
            // 3) same process
            for (int i = 0; i < candidates.Count; i++)
            {
                WindowInfo w = candidates[i];
                if (used.Contains(w.Hwnd)) continue;
                if (w.Process.Equals(e.Process, StringComparison.OrdinalIgnoreCase))
                    return w;
            }
            return null;
        }

        // ------------------------------------------------------------------
        // CAPTURE
        // ------------------------------------------------------------------
        public static List<LayoutEntry> Capture(List<WindowInfo> windows, AppConfig cfg, IntPtr onlyHwnd)
        {
            List<LayoutEntry> list = new List<LayoutEntry>();
            string[] excludes = cfg.ExcludeList();
            for (int i = 0; i < windows.Count; i++)
            {
                WindowInfo w = windows[i];
                if (onlyHwnd != IntPtr.Zero && w.Hwnd != onlyHwnd) continue;
                if (!PassesFilter(w, cfg, excludes)) continue;
                if (!Native.IsWindow(w.Hwnd)) continue;

                RECT r = w.Zoomed ? WindowScanner.NormalRect(w.Hwnd, w.Rect) : w.Rect;
                if (r.IsEmpty) continue;

                MonitorInfo mon = w.Monitor;
                RECT work = mon != null ? mon.WorkRect : new RECT(0, 0, r.Width, r.Height);

                LayoutEntry e = new LayoutEntry();
                e.Process = w.Process;
                e.Class = w.Class;
                e.Title = w.Title;
                e.Rect = r;
                e.Maximized = w.Zoomed;
                e.MonitorDevice = mon != null ? mon.Device : "";
                e.SavedWork = work;
                e.Full = cfg.SnapOnSave && cfg.SnapEnabled && w.CanResize
                    && CoversWorkArea(r, work, cfg.SnapThreshold);
                list.Add(e);
            }
            return list;
        }
    }
}
