using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace WindowFix
{
    internal static class Program
    {
        public const string Version = "1.1.0";
        public const string MainWindowProp = "WindowFix.MainWindow";
        public static AppConfig Cfg;
        public static readonly int ShowMainMessage = Native.RegisterWindowMessage("WindowFix.ShowMainWindow");

        public static event Action<string> LogLine;

        private static readonly object IoLock = new object();
        private static string logPath;

        [STAThread]
        private static int Main(string[] args)
        {
            Native.EnableDpiAwareness();
            AppConfig cfg = AppConfig.Load();
            Cfg = cfg;
            L.Set(cfg.Language);

            string cmd = "gui";
            string name = cfg.LastLayout;
            bool dryRun = false;
            bool startHidden = false;
            bool autoClose = false;
            bool restartWait = false;

            for (int i = 0; i < args.Length; i++)
            {
                string a = (args[i] ?? "").Trim();
                if (a.Length == 0) continue;
                string low = a.ToLowerInvariant();
                if (low == "-n" || low == "--dry-run") dryRun = true;
                else if (low == "--tray") startHidden = true;
                else if (low == "--smoke") autoClose = true;
                else if (low == "--restart") restartWait = true;
                else if (low == "/?" || low == "-h" || low == "--help") cmd = "help";
                else if (low == "gui" || low == "fit" || low == "restore" || low == "save"
                         || low == "list" || low == "selftest" || low == "help" || low == "dumpui")
                    cmd = low;
                else if (!low.StartsWith("-"))
                    name = a;
            }

            if (cmd != "gui")
            {
                try
                {
                    return RunCli(cmd, name, dryRun);
                }
                catch (Exception ex)
                {
                    Log(L.T("Error: ", "出错：") + ex);
                    return 1;
                }
            }

            return RunGui(cfg, startHidden, autoClose, restartWait);
        }

        // ------------------------------------------------------------------
        // GUI
        // ------------------------------------------------------------------
        private static int RunGui(AppConfig cfg, bool startHidden, bool autoClose, bool restartWait)
        {
            bool createdNew;
            using (Mutex mutex = new Mutex(true, "WindowFix.SingleInstance", out createdNew))
            {
                if (!createdNew && restartWait)
                {
                    // a restarted instance may find the previous process still shutting down:
                    // give it a moment, then take over the mutex
                    for (int i = 0; i < 20 && !createdNew; i++)
                    {
                        try
                        {
                            Thread.Sleep(150);
                            createdNew = mutex.WaitOne(0);
                        }
                        catch (AbandonedMutexException)
                        {
                            createdNew = true;
                        }
                        catch (Exception)
                        {
                            break;
                        }
                    }
                }

                if (!createdNew)
                {
                    // bring the already running window to the front (it may be hidden in the tray)
                    IntPtr existing = IntPtr.Zero;
                    try { existing = Native.FindWindowWithProp(MainWindowProp); }
                    catch (Exception) { }
                    if (existing != IntPtr.Zero && ShowMainMessage != 0)
                        Native.PostMessage(existing, ShowMainMessage, IntPtr.Zero, IntPtr.Zero);
                    else if (ShowMainMessage != 0)
                        Native.PostMessage(Native.HWND_BROADCAST, ShowMainMessage, IntPtr.Zero, IntPtr.Zero);
                    Log(L.T("WindowFix is already running; main window brought to front.",
                        "程序已经在运行，已唤出主界面。"));
                    return 0;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
                {
                    Log(L.T("UI exception: ", "界面异常：") + e.Exception.Message);
                };

                try
                {
                    Application.Run(new MainForm(cfg, startHidden, autoClose));
                }
                catch (Exception ex)
                {
                    Log(L.T("Startup failed: ", "启动失败：") + ex);
                    return 1;
                }
                GC.KeepAlive(mutex);
            }
            return 0;
        }

        // ------------------------------------------------------------------
        // command line
        // ------------------------------------------------------------------
        private static int RunCli(string cmd, string name, bool dryRun)
        {
            switch (cmd)
            {
                case "save":
                    Log(SaveLayoutNow(name));
                    return 0;
                case "restore":
                    if (!LayoutStore.Exists(name))
                    {
                        Log(L.T("Layout not found: ", "布局不存在：") + LayoutStore.PathFor(name));
                        return 2;
                    }
                    RestoreNow(name, dryRun);
                    return 0;
                case "fit":
                    FitNow(dryRun);
                    return 0;
                case "list":
                    ListWindows();
                    return 0;
                case "help":
                    Log(L.T("Usage: WindowFix.exe [gui | save [name] | restore [name] | fit | list | selftest] [--dry-run]",
                        "用法: WindowFix.exe [gui | save [名称] | restore [名称] | fit | list | selftest] [--dry-run]"));
                    return 0;
                case "selftest":
                    return SelfTest();
                case "dumpui":
                    return DumpUi();
            }
            return 0;
        }

        // ------------------------------------------------------------------
        // operations
        // ------------------------------------------------------------------
        public static string SaveLayoutNow(string name)
        {
            List<MonitorInfo> monitors = WindowScanner.GetMonitors();
            List<WindowInfo> wins = WindowScanner.Scan(monitors, false);
            List<LayoutEntry> entries = Ops.Capture(wins, Cfg, IntPtr.Zero);
            LayoutStore.Save(name, entries);
            Cfg.LastLayout = name;
            Cfg.Save();

            Log(string.Format(L.T("Saved {0} window(s) to {1}", "已保存 {0} 个窗口的布局 -> {1}"),
                entries.Count, LayoutStore.PathFor(name)));
            for (int i = 0; i < entries.Count; i++) Log("    · " + entries[i].Describe());
            return string.Format(L.T("Layout saved ({0} windows).", "布局已保存（{0} 个窗口）。"), entries.Count);
        }

        public static RestoreReport RestoreNow(string name, bool dryRun)
        {
            RestoreReport rep = new RestoreReport();
            List<LayoutEntry> entries = LayoutStore.Load(name);
            if (entries == null || entries.Count == 0)
            {
                Log(L.T("Layout file is missing or empty: ", "布局文件不存在或为空：") + LayoutStore.PathFor(name));
                return rep;
            }
            Cfg.LastLayout = name;

            List<MonitorInfo> monitors = WindowScanner.GetMonitors();
            List<WindowInfo> wins = WindowScanner.Scan(monitors, false);
            rep = Ops.Restore(wins, entries, monitors, Cfg, dryRun, IntPtr.Zero);

            for (int i = 0; i < rep.Lines.Count; i++) Log(rep.Lines[i]);
            Log(string.Format(L.T("{0}restore done: {1} adjusted, {2} missing, {3} failed.",
                    "{0}还原完成：调整 {1} 个，未找到 {2} 个，失败 {3} 个。"),
                dryRun ? L.T("[dry run] ", "[演练] ") : "", rep.Changed, rep.Missing, rep.Failed));
            return rep;
        }

        public static FitReport FitNow(bool dryRun)
        {
            List<MonitorInfo> monitors = WindowScanner.GetMonitors();
            List<WindowInfo> wins = WindowScanner.Scan(monitors, false);
            FitReport rep = Ops.Fit(wins, monitors, Cfg, dryRun, IntPtr.Zero);

            for (int i = 0; i < rep.Lines.Count; i++) Log(rep.Lines[i]);
            Log(string.Format(L.T("{0}fit done: {1} adjusted, {2} failed, {3} window(s) considered.",
                    "{0}贴合完成：调整 {1} 个，失败 {2} 个，可处理窗口 {3} 个。"),
                dryRun ? L.T("[dry run] ", "[演练] ") : "", rep.Changed, rep.Failed, rep.Scanned));
            return rep;
        }

        private static void ListWindows()
        {
            List<MonitorInfo> monitors = WindowScanner.GetMonitors();
            Log(L.T("Monitors:", "显示器："));
            for (int i = 0; i < monitors.Count; i++) Log("    " + monitors[i].Label);
            List<WindowInfo> wins = WindowScanner.Scan(monitors, false);
            Log(string.Format(L.T("Manageable windows: {0}", "可处理的窗口：{0}"), wins.Count));
            for (int i = 0; i < wins.Count; i++)
            {
                WindowInfo w = wins[i];
                Log("    " + w.Describe()
                    + "  [" + (w.Monitor != null ? w.Monitor.Device : "?") + "]"
                    + (w.CanResize ? "" : L.T("  [not resizable]", "  [不可调整大小]")));
            }
        }

        // ------------------------------------------------------------------
        // debug: log the geometry the form actually gets (used while developing the UI)
        // ------------------------------------------------------------------
        private static int DumpUi()
        {
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
            }
            catch (Exception) { }

            MainForm f = new MainForm(new AppConfig(), true, false);
            try
            {
                Log("dumpui before show: ClientSize=" + f.ClientSize + " Size=" + f.Size
                    + " Bounds=" + f.Bounds + " Dpi=" + f.DeviceDpi
                    + " AutoScaleDims=" + f.AutoScaleDimensions
                    + " CurrentAutoScaleDims=" + f.CurrentAutoScaleDimensions
                    + " AutoScaleMode=" + f.AutoScaleMode);
                f.Show();
                Application.DoEvents();
                Log("dumpui after show:  ClientSize=" + f.ClientSize + " Size=" + f.Size
                    + " Bounds=" + f.Bounds + " Dpi=" + f.DeviceDpi
                    + " AutoScaleDims=" + f.AutoScaleDimensions
                    + " CurrentAutoScaleDims=" + f.CurrentAutoScaleDimensions);
                Log("dumpui dpi debug: threadAwareness=" + Native.GetAwarenessFromDpiAwarenessContext(Native.GetThreadDpiAwarenessContext())
                    + " windowAwareness=" + Native.GetAwarenessFromDpiAwarenessContext(Native.GetWindowDpiAwarenessContext(f.Handle))
                    + " GetDpiForWindow=" + Native.GetDpiForWindow(f.Handle)
                    + " GetSystemMetrics=" + Native.GetSystemMetrics(0) + "x" + Native.GetSystemMetrics(1)
                    + " screen=" + Screen.PrimaryScreen.Bounds + " work=" + Screen.PrimaryScreen.WorkingArea);
                foreach (Control c in f.Controls)
                {
                    Log("dumpui content: " + c.GetType().Name + " Size=" + c.Size
                        + " PreferredSize=" + c.PreferredSize + " Dock=" + c.Dock);
                }
            }
            finally
            {
                f.Dispose();
            }
            return 0;
        }


        public static void Log(string msg)
        {
            string line = DateTime.Now.ToString("HH:mm:ss") + "  " + msg;
            lock (IoLock)
            {
                try
                {
                    if (logPath == null) logPath = Path.Combine(AppConfig.ExeDir, "WindowFix.log");
                    if (File.Exists(logPath))
                    {
                        FileInfo fi = new FileInfo(logPath);
                        if (fi.Length > 4 * 1024 * 1024) File.Delete(logPath);
                    }
                    File.AppendAllText(logPath, line + Environment.NewLine, new UTF8Encoding(false));
                }
                catch (Exception) { }
            }
            Action<string> h = LogLine;
            if (h != null)
            {
                try { h(line); }
                catch (Exception) { }
            }
            try { Console.WriteLine(line); }
            catch (Exception) { }
        }

        // ------------------------------------------------------------------
        // selftest (no external windows are touched)
        // ------------------------------------------------------------------
        private static int SelfTest()
        {
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
            }
            catch (Exception) { }

            StringBuilder report = new StringBuilder();
            int fail = 0;
            Action<string, bool> check = delegate(string label, bool ok)
            {
                report.AppendLine((ok ? "PASS  " : "FAIL  ") + label);
                if (!ok) fail++;
            };

            report.AppendLine("WindowFix selftest  " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            report.AppendLine("------------------------------------------------------------------------");

            // 1. geometry ---------------------------------------------------
            RECT savedWork = new RECT(0, 0, 1920, 1040);
            RECT curWork = new RECT(0, 0, 1280, 720);

            RECT r1 = Ops.ScaleRect(new RECT(0, 0, 1920, 1040), savedWork, curWork);
            check("ScaleRect: fullscreen -> fullscreen (" + r1 + ")",
                r1.Left == 0 && r1.Top == 0 && r1.Width == 1280 && r1.Height == 720);

            RECT r2 = Ops.ScaleRect(new RECT(100, 50, 1100, 650), savedWork, curWork);
            check("ScaleRect: window keeps proportional place (" + r2 + ")",
                Math.Abs(r2.Left - 67) <= 1 && Math.Abs(r2.Top - 35) <= 1
                && Math.Abs(r2.Width - 667) <= 1 && Math.Abs(r2.Height - 415) <= 1);

            RECT r3 = Ops.ClampRect(new RECT(1500, 900, 3000, 2000), curWork);
            check("ClampRect: oversized/offscreen -> work area (" + r3 + ")",
                r3.Left == 0 && r3.Top == 0 && r3.Width == 1280 && r3.Height == 720);

            RECT r4 = Ops.ClampRect(new RECT(1200, 700, 1400, 800), curWork);
            check("ClampRect: small window pushed on screen (" + r4 + ")",
                r4.Left == 1080 && r4.Top == 620 && r4.Width == 200 && r4.Height == 100);

            check("CoversWorkArea: 98% counts as full",
                Ops.CoversWorkArea(new RECT(6, 6, 1274, 714), curWork, 88));
            check("CoversWorkArea: 60% does not count as full",
                !Ops.CoversWorkArea(new RECT(100, 100, 900, 600), curWork, 88));

            // 2. layout (de)serialization ----------------------------------
            List<LayoutEntry> sample = new List<LayoutEntry>();
            LayoutEntry e = new LayoutEntry();
            e.Process = "explorer";
            e.Class = "CabinetWClass";
            e.Title = "Docs | Test";
            e.Rect = new RECT(10, 20, 810, 620);
            e.Maximized = true;
            e.MonitorDevice = @"\\.\DISPLAY1";
            e.SavedWork = new RECT(0, 0, 1920, 1040);
            e.Full = true;
            sample.Add(e);

            List<LayoutEntry> round = LayoutStore.Deserialize(LayoutStore.Serialize(sample));
            check("layout round-trip keeps fields",
                round.Count == 1
                && round[0].Process == e.Process && round[0].Class == e.Class && round[0].Title == e.Title
                && round[0].Rect.Left == 10 && round[0].Rect.Bottom == 620
                && round[0].Maximized && round[0].Full
                && round[0].MonitorDevice == e.MonitorDevice);

            // 3. config round-trip -----------------------------------------
            string tmpDir = Path.Combine(Path.GetTempPath(), "windowfix-selftest");
            try { Directory.CreateDirectory(tmpDir); }
            catch (Exception) { }
            string tmpCfg = Path.Combine(tmpDir, "settings.ini");
            AppConfig c1 = new AppConfig();
            c1.AutoFitOnDisplayChange = false;
            c1.SnapThreshold = 93;
            c1.OnlyExplorer = true;
            c1.Exclude = "game.exe;player.exe";
            c1.SaveTo(tmpCfg);
            AppConfig c2 = AppConfig.LoadFrom(tmpCfg);
            check("config round-trip",
                c2.AutoFitOnDisplayChange == false && c2.SnapThreshold == 93
                && c2.OnlyExplorer == true && c2.ExcludeList().Length == 2);

            // 4. live window tests -----------------------------------------
            using (Form f = new Form())
            {
                f.Text = "WindowFix SelfTest Window";
                f.FormBorderStyle = FormBorderStyle.Sizable;
                f.StartPosition = FormStartPosition.Manual;
                f.Bounds = new Rectangle(200, 150, 600, 400);
                f.Show();
                Application.DoEvents();

                List<MonitorInfo> monitors = WindowScanner.GetMonitors();
                MonitorInfo primary = WindowScanner.Primary(monitors);
                check("monitors detected (" + monitors.Count + ")", primary != null);
                if (primary != null)
                {
                    RECT work = primary.WorkRect;
                    AppConfig tcfg = new AppConfig();
                    tcfg.SnapEnabled = true;
                    tcfg.SnapThreshold = 88;
                    tcfg.SnapOnSave = true;

                    // 4a. "almost fullscreen" -> exactly fullscreen
                    Native.SetWindowPos(f.Handle, IntPtr.Zero,
                        work.Left + 6, work.Top + 6, work.Width - 12, work.Height - 12,
                        Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
                    Application.DoEvents();

                    RECT beforeFit;
                    Native.GetWindowRect(f.Handle, out beforeFit);
                    check("test window placed almost-fullscreen (" + beforeFit + ")",
                        Math.Abs(beforeFit.Width - (work.Width - 12)) <= 1);

                    List<WindowInfo> wins = WindowScanner.Scan(monitors, true);
                    bool seen = false;
                    for (int i = 0; i < wins.Count; i++) if (wins[i].Hwnd == f.Handle) seen = true;
                    check("scanner sees the test window", seen);

                    List<LayoutEntry> fullEntries = Ops.Capture(wins, tcfg, f.Handle);
                    check("capture marks almost-fullscreen window as 'full'",
                        fullEntries.Count == 1 && fullEntries[0].Full);

                    FitReport fr = Ops.Fit(wins, monitors, tcfg, false, f.Handle);
                    Application.DoEvents();
                    RECT afterFit;
                    Native.GetWindowRect(f.Handle, out afterFit);
                    check("fit snaps almost-fullscreen window to work area (" + afterFit + ")",
                        Ops.SameRect(afterFit, work));
                    report.AppendLine("      fit: changed=" + fr.Changed + " failed=" + fr.Failed);

                    // 4b. save / restore round-trip
                    RECT wanted = new RECT(work.Left + 150, work.Top + 120, work.Left + 150 + 720, work.Top + 120 + 420);
                    Native.SetWindowPos(f.Handle, IntPtr.Zero, wanted.Left, wanted.Top, wanted.Width, wanted.Height,
                        Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
                    Application.DoEvents();

                    wins = WindowScanner.Scan(monitors, true);
                    List<LayoutEntry> saved = Ops.Capture(wins, tcfg, f.Handle);
                    check("capture returns one entry", saved.Count == 1);
                    if (saved.Count == 1)
                    {
                        RECT captured = saved[0].Rect;
                        Native.SetWindowPos(f.Handle, IntPtr.Zero,
                            work.Left + 400, work.Top + 300, 500, 320,
                            Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
                        Application.DoEvents();

                        wins = WindowScanner.Scan(monitors, true);
                        RestoreReport rr = Ops.Restore(wins, saved, monitors, tcfg, false, f.Handle);
                        Application.DoEvents();

                        RECT afterRestore;
                        Native.GetWindowRect(f.Handle, out afterRestore);
                        check("restore puts window back (" + afterRestore + ")",
                            Ops.SameRect(afterRestore, captured));
                        report.AppendLine("      restore: changed=" + rr.Changed + " failed=" + rr.Failed);
                    }
                }

                f.Close();
                Application.DoEvents();
            }

            report.AppendLine("------------------------------------------------------------------------");
            report.AppendLine(fail == 0 ? "RESULT: ALL PASS" : ("RESULT: " + fail + " FAILED"));

            string path = Path.Combine(AppConfig.ExeDir, "selftest.log");
            try { File.WriteAllText(path, report.ToString(), new UTF8Encoding(true)); }
            catch (Exception) { }
            try { Console.Write(report.ToString()); }
            catch (Exception) { }
            return fail == 0 ? 0 : 1;
        }
    }
}
