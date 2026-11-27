using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WindowFix
{
    public class MainForm : Form
    {
        private const int HOTKEY_RESTORE = 0x1001;
        private const int HOTKEY_FIT = 0x1002;

        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "WindowFix";

        private readonly AppConfig cfg;
        private readonly bool startHidden;
        private readonly bool autoClose;

        private readonly float uiScale;
        private FlowLayoutPanel flow;
        private TextBox logBox;
        private CheckBox chkOnlyExplorer;
        private CheckBox chkSnap;
        private CheckBox chkSnapOnSave;
        private CheckBox chkAutoFit;
        private CheckBox chkAutoRestore;
        private CheckBox chkAutoNew;
        private CheckBox chkAutoStart;
        private ComboBox cbLanguage;
        private NumericUpDown numThreshold;
        private TextBox txtExclude;

        private NotifyIcon tray;
        private ContextMenuStrip trayMenu;
        private Timer debounceTimer;
        private Timer followUpTimer;
        private Timer pollTimer;
        private Timer watchTimer;
        private Timer smokeTimer;

        private readonly HashSet<IntPtr> seenWindows = new HashSet<IntPtr>();
        private readonly Dictionary<IntPtr, DateTime> watchFresh = new Dictionary<IntPtr, DateTime>();
        private readonly Dictionary<IntPtr, RECT> watchRects = new Dictionary<IntPtr, RECT>();
        private bool watchPrimed;

        private string lastMonitorSig = "";
        private bool loadingUi;
        private bool exiting;
        private bool balloonShown;
        private bool hotkeysOk;

        public MainForm(AppConfig cfg, bool startHidden, bool autoClose)
        {
            this.cfg = cfg;
            this.startHidden = startHidden;
            this.autoClose = autoClose;
            this.uiScale = DetectUiScale();

            SuspendLayout();
            BuildUi();
            ResumeLayout(true);

            LoadUiFromConfig();
            SetupTray();
            SetupTimers();

            this.lastMonitorSig = MonitorSignature();

            Program.LogLine += OnProgramLog;
            this.FormClosed += delegate { Program.LogLine -= OnProgramLog; };
        }

        // ------------------------------------------------------------------
        // DPI: we scale the pixel geometry ourselves, because point-sized fonts
        // are already DPI aware. This keeps the window correct on 125%/150%/175%.
        // ------------------------------------------------------------------
        private static float DetectUiScale()
        {
            try
            {
                uint dpi = Native.GetDpiForSystem();
                if (dpi >= 72 && dpi <= 480) return dpi / 96f;
            }
            catch (Exception) { }
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    float dpi = g.DpiX;
                    if (dpi >= 72 && dpi <= 480) return dpi / 96f;
                }
            }
            catch (Exception) { }
            return 1f;
        }

        private int P(int dip)
        {
            return (int)Math.Round(dip * uiScale);
        }

        private Padding PM(int left, int top, int right, int bottom)
        {
            return new Padding(P(left), P(top), P(right), P(bottom));
        }

        // ------------------------------------------------------------------
        // UI
        // ------------------------------------------------------------------
        private void BuildUi()
        {
            this.Text = L.AppName;
            this.Font = SystemFonts.MessageBoxFont;
            this.AutoScaleMode = AutoScaleMode.None;
            this.ClientSize = new Size(P(620), P(700));
            this.MinimumSize = new Size(P(520), P(360));
            this.StartPosition = FormStartPosition.CenterScreen;
            this.MaximizeBox = false;
            try { this.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch (Exception) { }

            Panel host = new Panel();
            host.Dock = DockStyle.Fill;
            host.AutoScroll = true;
            host.Padding = new Padding(0);
            this.Controls.Add(host);

            flow = new FlowLayoutPanel();
            flow.FlowDirection = FlowDirection.TopDown;
            flow.WrapContents = false;
            flow.AutoSize = true;
            flow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            flow.Dock = DockStyle.Top;
            flow.Padding = PM(16, 12, 16, 10);
            host.Controls.Add(flow);

            Label title = new Label();
            title.Text = L.AppName;
            title.Font = new Font(this.Font.FontFamily, 15F, FontStyle.Bold);
            title.AutoSize = true;
            title.Margin = PM(0, 0, 0, 2);
            flow.Controls.Add(title);

            Label subtitle = new Label();
            subtitle.Text = L.T("After a resolution or display-scaling change, put windows back where they belong and snap almost-fullscreen windows to fill the work area.", "分辨率 / 显示比例切换后，把窗口一键摆回该在的位置，并让“差点满屏”的窗口精确铺满。");
            subtitle.ForeColor = Color.DimGray;
            subtitle.AutoSize = true;
            subtitle.MaximumSize = new Size(P(560), 0);
            subtitle.Margin = PM(0, 0, 0, 10);
            flow.Controls.Add(subtitle);

            flow.Controls.Add(MakeBigButton(L.T("1) Save current layout (click once while windows look right)", "① 保存当前布局（窗口摆放正常时点一次）"), OnSaveClick));
            flow.Controls.Add(MakeBigButton(L.T("2) Restore layout (same relative placement, any resolution)", "② 一键还原布局（按保存时的比例还原）"), OnRestoreClick));
            flow.Controls.Add(MakeBigButton(L.T("3) Fit to screen (snap almost-fullscreen windows)", "③ 一键贴合屏幕（差一点的窗口吸附满屏）"), OnFitClick));

            Label hint = new Label();
            hint.Text = L.T("Hotkeys: Ctrl + Alt + R restore layout    ·    Ctrl + Alt + F fit to screen", "快捷键：Ctrl + Alt + R 还原布局    ·    Ctrl + Alt + F 贴合屏幕");
            hint.ForeColor = Color.DimGray;
            hint.AutoSize = true;
            hint.MaximumSize = new Size(P(560), 0);
            hint.Margin = PM(2, 2, 0, 10);
            flow.Controls.Add(hint);

            flow.Controls.Add(MakeSection(L.T("Options", "选项")));

            // two columns of check boxes to keep the window compact
            FlowLayoutPanel columns = new FlowLayoutPanel();
            columns.FlowDirection = FlowDirection.LeftToRight;
            columns.WrapContents = false;
            columns.AutoSize = true;
            columns.Margin = PM(0, 0, 0, 2);

            FlowLayoutPanel colA = new FlowLayoutPanel();
            colA.FlowDirection = FlowDirection.TopDown;
            colA.WrapContents = false;
            colA.AutoSize = true;
            colA.Margin = PM(0, 0, 10, 0);

            FlowLayoutPanel colB = new FlowLayoutPanel();
            colB.FlowDirection = FlowDirection.TopDown;
            colB.WrapContents = false;
            colB.AutoSize = true;
            colB.Margin = new Padding(0);

            chkOnlyExplorer = MakeCheck(L.T("File Explorer windows only", "只处理文件资源管理器"));
            chkOnlyExplorer.CheckedChanged += delegate { ApplyUiToConfig(); };
            chkSnap = MakeCheck(L.T("Snap almost-fullscreen windows", "满屏吸附（差一点就铺满）"));
            chkSnap.CheckedChanged += delegate { ApplyUiToConfig(); };
            chkSnapOnSave = MakeCheck(L.T("Remember almost-fullscreen as full", "保存时近似满屏记作满屏"));
            chkSnapOnSave.CheckedChanged += delegate { ApplyUiToConfig(); };
            chkAutoFit = MakeCheck(L.T("Auto-fit after resolution change", "分辨率变化后自动贴合"));
            chkAutoFit.CheckedChanged += delegate { ApplyUiToConfig(); };
            chkAutoRestore = MakeCheck(L.T("Auto-restore layout after change", "分辨率变化后自动还原布局"));
            chkAutoRestore.CheckedChanged += delegate { ApplyUiToConfig(); };
            chkAutoNew = MakeCheck(L.T("Auto-correct new windows", "新窗口出现时自动矫正"));
            chkAutoNew.CheckedChanged += delegate { ApplyUiToConfig(); };
            chkAutoStart = MakeCheck(L.T("Start with Windows", "开机自动启动"));
            chkAutoStart.CheckedChanged += delegate { OnAutoStartChanged(); };

            colA.Controls.Add(chkOnlyExplorer);
            colA.Controls.Add(chkSnap);
            colA.Controls.Add(chkSnapOnSave);
            colA.Controls.Add(chkAutoStart);
            colB.Controls.Add(chkAutoFit);
            colB.Controls.Add(chkAutoRestore);
            colB.Controls.Add(chkAutoNew);

            columns.Controls.Add(colA);
            columns.Controls.Add(colB);
            flow.Controls.Add(columns);

            FlowLayoutPanel thresholdRow = new FlowLayoutPanel();
            thresholdRow.FlowDirection = FlowDirection.LeftToRight;
            thresholdRow.WrapContents = false;
            thresholdRow.AutoSize = true;
            thresholdRow.Margin = PM(2, 6, 0, 4);

            Label lblThreshold = new Label();
            lblThreshold.Text = L.T("Snap threshold: fill when covering more than", "满屏吸附阈值：覆盖工作区超过");
            lblThreshold.AutoSize = true;
            lblThreshold.Margin = PM(0, 5, 4, 0);
            thresholdRow.Controls.Add(lblThreshold);

            numThreshold = new NumericUpDown();
            numThreshold.Minimum = 50;
            numThreshold.Maximum = 100;
            numThreshold.Width = P(58);
            numThreshold.Margin = PM(0, 3, 4, 0);
            numThreshold.ValueChanged += delegate { ApplyUiToConfig(); };
            thresholdRow.Controls.Add(numThreshold);

            Label lblPercent = new Label();
            lblPercent.Text = L.T("% of the work area", "% 就铺满整屏");
            lblPercent.AutoSize = true;
            lblPercent.Margin = PM(0, 5, 0, 0);
            thresholdRow.Controls.Add(lblPercent);
            flow.Controls.Add(thresholdRow);

            Label lblExclude = new Label();
            lblExclude.Text = L.T("Excluded processes (separated by ; , e.g. game.exe):", "排除的进程（用 ; 分隔，例如 game.exe）：");
            lblExclude.AutoSize = true;
            lblExclude.Margin = PM(2, 6, 0, 2);
            flow.Controls.Add(lblExclude);

            txtExclude = new TextBox();
            txtExclude.Width = P(560);
            txtExclude.Margin = PM(2, 0, 0, 6);
            txtExclude.Leave += delegate { ApplyUiToConfig(); };
            txtExclude.TextChanged += delegate { ApplyUiToConfig(); };
            flow.Controls.Add(txtExclude);

            FlowLayoutPanel langRow = new FlowLayoutPanel();
            langRow.FlowDirection = FlowDirection.LeftToRight;
            langRow.WrapContents = false;
            langRow.AutoSize = true;
            langRow.Margin = PM(2, 2, 0, 4);

            Label lblLang = new Label();
            lblLang.Text = L.T("Language:", "界面语言：");
            lblLang.AutoSize = true;
            lblLang.Margin = PM(0, 5, 6, 0);
            langRow.Controls.Add(lblLang);

            cbLanguage = new ComboBox();
            cbLanguage.DropDownStyle = ComboBoxStyle.DropDownList;
            cbLanguage.Width = P(150);
            cbLanguage.Margin = PM(0, 2, 0, 0);
            cbLanguage.Items.Add(new LangItem("English", "en"));
            cbLanguage.Items.Add(new LangItem("中文", "zh"));
            cbLanguage.Items.Add(new LangItem(L.T("Follow system", "跟随系统"), "auto"));
            cbLanguage.SelectedIndexChanged += delegate { OnLanguageChanged(); };
            langRow.Controls.Add(cbLanguage);
            flow.Controls.Add(langRow);

            flow.Controls.Add(MakeSection(L.T("Log", "日志")));

            logBox = new TextBox();
            logBox.Multiline = true;
            logBox.ReadOnly = true;
            logBox.WordWrap = false;
            logBox.ScrollBars = ScrollBars.Both;
            logBox.Size = new Size(P(560), P(140));
            logBox.BackColor = Color.FromArgb(250, 250, 250);
            logBox.Font = new Font("Consolas", 9F);
            logBox.Margin = PM(2, 2, 0, 8);
            flow.Controls.Add(logBox);

            Label footer = new Label();
            footer.Text = L.T("Closing the window hides it to the tray (it keeps working in the background); right-click the tray icon to quit.", "关闭窗口 = 最小化到托盘（后台继续工作）；右键托盘图标可退出程序。");
            footer.ForeColor = Color.DimGray;
            footer.AutoSize = true;
            footer.MaximumSize = new Size(P(560), 0);
            footer.Margin = new Padding(0);
            flow.Controls.Add(footer);
        }

        private Button MakeBigButton(string text, EventHandler handler)
        {
            Button b = new Button();
            b.Text = text;
            b.Size = new Size(P(560), P(38));
            b.TextAlign = ContentAlignment.MiddleLeft;
            b.Padding = PM(12, 0, 0, 0);
            b.Margin = PM(2, 0, 0, 7);
            b.UseVisualStyleBackColor = true;
            b.Click += handler;
            return b;
        }

        private Label MakeSection(string text)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = new Font(this.Font, FontStyle.Bold);
            l.AutoSize = true;
            l.Margin = PM(2, 6, 0, 3);
            return l;
        }

        private CheckBox MakeCheck(string text)
        {
            CheckBox c = new CheckBox();
            c.Text = text;
            c.AutoSize = true;
            c.Margin = PM(2, 3, 0, 3);
            return c;
        }

        // ------------------------------------------------------------------
        // settings <-> ui
        // ------------------------------------------------------------------
        private void LoadUiFromConfig()
        {
            loadingUi = true;
            try
            {
                chkOnlyExplorer.Checked = cfg.OnlyExplorer;
                chkSnap.Checked = cfg.SnapEnabled;
                chkSnapOnSave.Checked = cfg.SnapOnSave;
                chkAutoFit.Checked = cfg.AutoFitOnDisplayChange;
                chkAutoRestore.Checked = cfg.AutoRestoreOnDisplayChange;
                chkAutoNew.Checked = cfg.AutoFixNewWindows;
                chkAutoStart.Checked = IsAutoStartEnabled();
                numThreshold.Value = Math.Max(numThreshold.Minimum, Math.Min(numThreshold.Maximum, cfg.SnapThreshold));
                txtExclude.Text = cfg.Exclude == null ? "" : cfg.Exclude;
                SelectLanguageItem(cfg.Language);
            }
            finally
            {
                loadingUi = false;
            }
        }

        private void SelectLanguageItem(string value)
        {
            for (int i = 0; i < cbLanguage.Items.Count; i++)
            {
                LangItem it = cbLanguage.Items[i] as LangItem;
                if (it != null && it.Value == value)
                {
                    cbLanguage.SelectedIndex = i;
                    return;
                }
            }
            cbLanguage.SelectedIndex = 0;
        }

        private void OnLanguageChanged()
        {
            if (loadingUi || cbLanguage.SelectedItem == null) return;
            LangItem item = cbLanguage.SelectedItem as LangItem;
            if (item == null) return;
            if (item.Value == cfg.Language) return;

            DialogResult r = MessageBox.Show(
                L.T("The new language takes effect after a restart. Restart WindowFix now?",
                    "界面语言将在重启后生效，是否立即重启？"),
                L.T("Language", "语言"),
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
            if (r != DialogResult.OK)
            {
                loadingUi = true;
                SelectLanguageItem(cfg.Language);
                loadingUi = false;
                return;
            }

            cfg.Language = item.Value;
            cfg.Save();
            RestartApp();
        }

        private void RestartApp()
        {
            try
            {
                string args = startHidden ? "--tray --restart" : "--restart";
                Process.Start(Application.ExecutablePath, args);
            }
            catch (Exception) { }
            exiting = true;
            Close();
            Application.Exit();
        }

        private class LangItem
        {
            public readonly string Text;
            public readonly string Value;

            public LangItem(string text, string value)
            {
                Text = text;
                Value = value;
            }

            public override string ToString()
            {
                return Text;
            }
        }

        private void ApplyUiToConfig()
        {
            if (loadingUi) return;
            cfg.OnlyExplorer = chkOnlyExplorer.Checked;
            cfg.SnapEnabled = chkSnap.Checked;
            cfg.SnapOnSave = chkSnapOnSave.Checked;
            cfg.AutoFitOnDisplayChange = chkAutoFit.Checked;
            cfg.AutoRestoreOnDisplayChange = chkAutoRestore.Checked;
            cfg.AutoFixNewWindows = chkAutoNew.Checked;
            if (!cfg.AutoFixNewWindows) watchPrimed = false;
            cfg.SnapThreshold = (int)numThreshold.Value;
            cfg.Exclude = txtExclude.Text;
            cfg.Save();
        }

        private bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (k == null) return false;
                    object v = k.GetValue(RunValueName);
                    return v != null && v.ToString().Length > 0;
                }
            }
            catch (Exception) { return false; }
        }

        private void OnAutoStartChanged()
        {
            if (loadingUi) return;
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (k == null)
                    {
                        Program.Log(L.T("Cannot open the startup registry key; the setting was not applied.", "无法打开开机启动的注册表项，设置未生效。"));
                        return;
                    }
                    if (chkAutoStart.Checked)
                    {
                        k.SetValue(RunValueName, "\"" + Application.ExecutablePath + "\" --tray");
                        Program.Log(L.T("Autostart enabled (runs in the tray at logon).", "已设置开机自动启动（后台托盘运行）。"));
                    }
                    else
                    {
                        k.DeleteValue(RunValueName, false);
                        Program.Log(L.T("Autostart disabled.", "已取消开机自动启动。"));
                    }
                }
            }
            catch (Exception ex)
            {
                Program.Log(L.T("Failed to change autostart: ", "设置开机启动失败：") + ex.Message);
            }
        }

        // ------------------------------------------------------------------
        // tray / timers
        // ------------------------------------------------------------------
        private void SetupTray()
        {
            trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add(L.T("Show main window", "显示主界面"), null, delegate { ShowMain(); });
            trayMenu.Items.Add(L.T("Restore layout", "一键还原布局"), null, delegate { OnRestoreClick(null, EventArgs.Empty); });
            trayMenu.Items.Add(L.T("Fit to screen", "一键贴合屏幕"), null, delegate { OnFitClick(null, EventArgs.Empty); });
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add(L.T("Quit", "退出"), null, delegate { ExitApp(); });

            tray = new NotifyIcon();
            tray.Icon = this.Icon != null ? this.Icon : SystemIcons.Application;
            tray.Text = L.AppName;
            tray.ContextMenuStrip = trayMenu;
            tray.Visible = true;
            tray.DoubleClick += delegate { ShowMain(); };
        }

        private void SetupTimers()
        {
            debounceTimer = new Timer();
            debounceTimer.Interval = Math.Max(300, cfg.DelayMs);
            debounceTimer.Tick += delegate
            {
                debounceTimer.Stop();
                RunAutoTask();
            };

            followUpTimer = new Timer();
            followUpTimer.Interval = 5000;
            followUpTimer.Tick += delegate { RunFollowUp(); };

            pollTimer = new Timer();
            pollTimer.Interval = 2500;
            pollTimer.Tick += delegate { CheckMonitorChange(); };
            pollTimer.Start();

            watchTimer = new Timer();
            watchTimer.Interval = 2000;
            watchTimer.Tick += delegate { CheckNewWindows(); };
            watchTimer.Start();
        }

        private string MonitorSignature()
        {
            List<MonitorInfo> ms = WindowScanner.GetMonitors();
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < ms.Count; i++)
            {
                sb.Append(ms[i].Device).Append(':')
                  .Append(ms[i].MonitorRect.ToString()).Append('|');
            }
            return sb.ToString();
        }

        private void CheckMonitorChange()
        {
            string sig = MonitorSignature();
            if (sig == lastMonitorSig) return;
            lastMonitorSig = sig;
            if (!cfg.AutoFitOnDisplayChange && !cfg.AutoRestoreOnDisplayChange) return;
            ScheduleAuto(L.T("Display / resolution change detected", "检测到显示器/分辨率变化"));
        }

        private void ScheduleAuto(string why)
        {
            if (!cfg.AutoFitOnDisplayChange && !cfg.AutoRestoreOnDisplayChange) return;
            debounceTimer.Stop();
            debounceTimer.Interval = Math.Max(300, cfg.DelayMs);
            debounceTimer.Start();
            Program.Log(why + L.T(" — fixing windows in ", "，将在 ") + (debounceTimer.Interval / 1000.0).ToString("0.0") + L.T(" s…", " 秒后自动处理窗口…"));
        }

        private void RunAutoTask()
        {
            ExecuteAuto();
            // second pass: some programs only restore their windows a few seconds later
            if (followUpTimer != null)
            {
                followUpTimer.Stop();
                followUpTimer.Start();
            }
        }

        private void RunFollowUp()
        {
            if (followUpTimer != null) followUpTimer.Stop();
            if (!cfg.AutoFitOnDisplayChange && !cfg.AutoRestoreOnDisplayChange) return;
            ExecuteAuto();
        }

        private void ExecuteAuto()
        {
            lastMonitorSig = MonitorSignature();
            try
            {
                if (cfg.AutoRestoreOnDisplayChange && LayoutStore.Exists(cfg.LastLayout))
                    Program.RestoreNow(cfg.LastLayout, false);
                else
                    Program.FitNow(false);
            }
            catch (Exception ex)
            {
                Program.Log(L.T("Auto task failed: ", "自动处理失败：") + ex.Message);
            }
        }

        // windows that appear later (never opened during the resolution switch) are
        // corrected as soon as they appear; each new window is watched for 15 seconds
        // so that programs which set their final geometry a moment later are covered too.
        private void CheckNewWindows()
        {
            if (!cfg.AutoFixNewWindows)
            {
                watchPrimed = false;
                watchFresh.Clear();
                watchRects.Clear();
                return;
            }

            List<MonitorInfo> monitors;
            List<WindowInfo> wins;
            try
            {
                monitors = WindowScanner.GetMonitors();
                wins = WindowScanner.Scan(monitors, false);
            }
            catch (Exception)
            {
                return;
            }

            if (!watchPrimed)
            {
                seenWindows.Clear();
                for (int i = 0; i < wins.Count; i++) seenWindows.Add(wins[i].Hwnd);
                watchFresh.Clear();
                watchRects.Clear();
                watchPrimed = true;
                return;
            }

            DateTime now = DateTime.Now;
            List<IntPtr> expired = new List<IntPtr>();
            foreach (KeyValuePair<IntPtr, DateTime> kv in watchFresh)
            {
                if ((now - kv.Value).TotalSeconds > 15) expired.Add(kv.Key);
            }
            for (int i = 0; i < expired.Count; i++)
            {
                watchFresh.Remove(expired[i]);
                watchRects.Remove(expired[i]);
            }

            List<WindowInfo> toCheck = new List<WindowInfo>();
            for (int i = 0; i < wins.Count; i++)
            {
                WindowInfo w = wins[i];
                if (seenWindows.Add(w.Hwnd)) watchFresh[w.Hwnd] = now;
                if (watchFresh.ContainsKey(w.Hwnd)) toCheck.Add(w);
            }
            if (seenWindows.Count > 3000)
            {
                seenWindows.Clear();
                for (int i = 0; i < wins.Count; i++) seenWindows.Add(wins[i].Hwnd);
            }
            if (toCheck.Count == 0) return;

            // never fight a window that is being dragged / resized at this moment
            bool mouseDown = (Native.GetAsyncKeyState(0x01) & 0x8000) != 0;
            IntPtr foreground = Native.GetForegroundWindow();
            List<WindowInfo> candidates = new List<WindowInfo>();
            for (int i = 0; i < toCheck.Count; i++)
            {
                WindowInfo w = toCheck[i];
                RECT prev;
                bool moving = watchRects.TryGetValue(w.Hwnd, out prev) && !Ops.SameRect(prev, w.Rect);
                watchRects[w.Hwnd] = w.Rect;
                if (moving) continue;
                if (mouseDown && w.Hwnd == foreground) continue;
                candidates.Add(w);
            }
            if (candidates.Count == 0) return;

            try
            {
                FitReport rep = Ops.Fit(candidates, monitors, cfg, false, IntPtr.Zero);
                if (rep.Changed > 0 || rep.Failed > 0)
                {
                    for (int i = 0; i < rep.Lines.Count; i++) Program.Log("    " + rep.Lines[i]);
                    if (rep.Changed > 0)
                        Program.Log(string.Format(L.T("Auto-corrected {0} new window(s).", "新窗口自动矫正：调整了 {0} 个窗口。"), rep.Changed));
                }
            }
            catch (Exception ex)
            {
                Program.Log(L.T("New-window correction failed: ", "新窗口矫正失败：") + ex.Message);
            }
        }

        // ------------------------------------------------------------------
        // actions
        // ------------------------------------------------------------------
        private void OnSaveClick(object sender, EventArgs e)
        {
            try
            {
                Program.SaveLayoutNow(cfg.LastLayout);
            }
            catch (Exception ex)
            {
                Program.Log(L.T("Saving layout failed: ", "保存布局失败：") + ex.Message);
            }
        }

        private void OnRestoreClick(object sender, EventArgs e)
        {
            try
            {
                if (!LayoutStore.Exists(cfg.LastLayout))
                {
                    Program.Log(L.T("No layout saved yet: arrange the windows first, then click [1) Save current layout].", "还没有保存过布局：请先把窗口摆到满意的位置，再点【① 保存当前布局】。"));
                    return;
                }
                Program.RestoreNow(cfg.LastLayout, false);
            }
            catch (Exception ex)
            {
                Program.Log(L.T("Restore failed: ", "还原失败：") + ex.Message);
            }
        }

        private void OnFitClick(object sender, EventArgs e)
        {
            try
            {
                Program.FitNow(false);
            }
            catch (Exception ex)
            {
                Program.Log(L.T("Fit failed: ", "贴合失败：") + ex.Message);
            }
        }

        // ------------------------------------------------------------------
        // window lifecycle
        // ------------------------------------------------------------------
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);

            if (startHidden)
                HideToTray(false);

            if (autoClose)
            {
                smokeTimer = new Timer();
                smokeTimer.Interval = 1800;
                smokeTimer.Tick += delegate
                {
                    smokeTimer.Stop();
                    exiting = true;
                    Close();
                };
                smokeTimer.Start();
            }

            LogEnvironment();
        }

        private void LogEnvironment()
        {
            Program.Log(L.AppName + " v" + Program.Version + L.T(" started.", " 已启动。"));
            List<MonitorInfo> ms = WindowScanner.GetMonitors();
            for (int i = 0; i < ms.Count; i++) Program.Log(L.T("Monitor: ", "显示器：") + ms[i].Label);

            if (LayoutStore.Exists(cfg.LastLayout))
            {
                List<LayoutEntry> entries = LayoutStore.Load(cfg.LastLayout);
                Program.Log(string.Format(L.T("Saved layout: {0} ({1} windows)", "已保存的布局：{0}（{1} 个窗口）"),
                    cfg.LastLayout, entries == null ? 0 : entries.Count));
            }
            else
            {
                Program.Log(L.T("No layout saved yet. Arrange the windows, then click [1) Save current layout].", "还没有保存过布局。请先把窗口摆好，然后点【① 保存当前布局】。"));
            }

            if (cfg.Hotkeys && !hotkeysOk)
                Program.Log(L.T("Note: hotkey registration was incomplete; use the buttons or the tray menu.", "提示：快捷键注册不完整，可以用主界面按钮或托盘菜单操作。"));

            if (cfg.AutoFixNewWindows)
                Program.Log(L.T("Auto-correct new windows is on: windows opened later (even never-opened ones) are checked when they appear.", "已启用新窗口自动矫正：之后新打开（或从没打开过）的窗口出现时会自动检查一次。"));
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { Native.SetProp(Handle, Program.MainWindowProp, new IntPtr(1)); }
            catch (Exception) { }
            RegisterHotkeys();
        }

        private void RegisterHotkeys()
        {
            if (!cfg.Hotkeys) return;
            bool r1 = Native.RegisterHotKey(Handle, HOTKEY_RESTORE,
                Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT, (uint)Keys.R);
            bool r2 = Native.RegisterHotKey(Handle, HOTKEY_FIT,
                Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT, (uint)Keys.F);
            hotkeysOk = r1 && r2;
            if (!r1) Program.Log(L.T("Note: hotkey Ctrl+Alt+R is used by another program; registration failed.", "提示：快捷键 Ctrl+Alt+R 被其他程序占用，注册失败。"));
            if (!r2) Program.Log(L.T("Note: hotkey Ctrl+Alt+F is used by another program; registration failed.", "提示：快捷键 Ctrl+Alt+F 被其他程序占用，注册失败。"));
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (cfg.Hotkeys)
            {
                Native.UnregisterHotKey(Handle, HOTKEY_RESTORE);
                Native.UnregisterHotKey(Handle, HOTKEY_FIT);
            }
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                if (id == HOTKEY_RESTORE) OnRestoreClick(null, EventArgs.Empty);
                else if (id == HOTKEY_FIT) OnFitClick(null, EventArgs.Empty);
                return;
            }
            if (m.Msg == Native.WM_DISPLAYCHANGE)
            {
                ScheduleAuto(L.T("System reported a display change", "系统报告显示设置变化"));
            }
            if (m.Msg == Program.ShowMainMessage && m.Msg != 0)
            {
                ShowMain();
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideToTray(true);
                return;
            }
            base.OnFormClosing(e);
        }

        private void HideToTray(bool showBalloon)
        {
            Hide();
            ShowInTaskbar = false;
            if (showBalloon && !balloonShown && tray != null)
            {
                balloonShown = true;
                try
                {
                    tray.ShowBalloonTip(2500, L.AppName,
                        L.T("WindowFix is still running in the tray. Right-click the tray icon to quit.", "程序已最小化到托盘，仍在后台工作。右键托盘图标可以退出。"),
                        ToolTipIcon.Info);
                }
                catch (Exception) { }
            }
        }

        private void ShowMain()
        {
            try
            {
                ShowInTaskbar = true;
                if (!Visible) Show();
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                BringToFront();
                Activate();
                Native.SetForegroundWindow(this.Handle);
                Program.Log(L.T("Main window shown.", "已显示主界面。"));
            }
            catch (Exception) { }
        }

        private void ExitApp()
        {
            exiting = true;
            try
            {
                if (tray != null) tray.Visible = false;
            }
            catch (Exception) { }
            Close();
            Application.Exit();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try
            {
                if (pollTimer != null) pollTimer.Stop();
                if (debounceTimer != null) debounceTimer.Stop();
                if (followUpTimer != null) followUpTimer.Stop();
                if (watchTimer != null) watchTimer.Stop();
                if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; }
            }
            catch (Exception) { }
            base.OnFormClosed(e);
        }

        // ------------------------------------------------------------------
        // log
        // ------------------------------------------------------------------
        private void OnProgramLog(string line)
        {
            if (logBox == null) return;
            try
            {
                if (logBox.TextLength > 300000) logBox.Clear();
                logBox.AppendText(line + Environment.NewLine);
                logBox.SelectionStart = logBox.TextLength;
                logBox.ScrollToCaret();
            }
            catch (Exception) { }
        }

        public void Log(string line)
        {
            OnProgramLog(line);
        }
    }
}
