using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace DshWslShell
{
    internal sealed class ShellForm : Form
    {
        private const string AppTitle = "DSH WSL Shell";
        private const int WM_SIZE = 0x0005;
        private const int WM_WINDOWPOSCHANGED = 0x0047;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr hWnd, out RECT rect);

        [DllImport("user32.dll")]
        private static extern bool ClientToScreen(IntPtr hWnd, ref POINT point);

        private readonly ShellSettings _settings;
        private readonly DshServer _server;
        private readonly WebView2 _web;
        private TitleBar _titleBar;
        private NotifyIcon _tray;
        private ContextMenuStrip _trayMenu;
        private ToolStripMenuItem _restartItem;
        private ToolStripMenuItem _browserItem;
        private readonly EventWaitHandle _activateEvent;
        private readonly EventWaitHandle _exitEvent;
        private readonly Thread _activateThread;
        private readonly Icon _appIcon;
        private readonly bool _dark;
        private readonly bool _openSettingsOnLaunch;
        private readonly float _scale;
        private bool _exiting;
        private bool _webReady;
        private string _pendingNavigationUrl;
        private string _pendingFailureMessage;
        private string _pendingFailureDetail;
        private bool _clampingMaximized;
        private int _frameLeft;
        private int _frameTop;
        private int _frameRight;
        private int _frameBottom;

        public ShellForm(ShellSettings settings, EventWaitHandle activateEvent, EventWaitHandle exitEvent, bool openSettingsOnLaunch)
        {
            _settings = settings;
            _settings.Normalize();
            _activateEvent = activateEvent;
            _exitEvent = exitEvent;
            _openSettingsOnLaunch = openSettingsOnLaunch;
            _dark = NativeMethods.SystemUsesDarkTheme();
            _scale = GetSystemScale();
            _appIcon = LoadAppIcon();

            _server = new DshServer();
            _server.UrlReady += OnServerUrlReady;
            _server.Failed += OnServerFailed;

            Text = AppTitle;
            Icon = _appIcon;
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = true;
            MinimizeBox = true;
            // The main form only hosts a DPI-aware WebView2; its own bounds are
            // scaled explicitly below so DIP measurements stay predictable.
            AutoScaleMode = AutoScaleMode.None;
            // Keep this small enough for a window manager (GlazeWM) to snap the
            // shell into a narrow tile; DSH's own layout is responsive.
            MinimumSize = new Size((int)Math.Round(360 * _scale), (int)Math.Round(280 * _scale));
            BackColor = ThemeBackground();
            DoubleBuffered = true;
            StartPosition = FormStartPosition.CenterScreen;

            _web = new WebView2();
            _web.Dock = DockStyle.None;
            _web.DefaultBackgroundColor = ThemeBackground();
            Controls.Add(_web);
            _titleBar = new TitleBar(this, _appIcon, _dark, _scale);
            _titleBar.Dock = DockStyle.None;
            Controls.Add(_titleBar);
            _titleBar.SettingsRequested += delegate { OpenSettings(); };
            LayoutContent();

            BuildTray();
            ApplyInitialPlacement();

            Load += OnFormLoad;
            FormClosing += OnFormClosing;
            FormClosed += OnFormClosed;
            Shown += OnFormShown;

            _activateThread = new Thread(ActivateLoop);
            _activateThread.IsBackground = true;
            _activateThread.Name = "DSH WSL Shell activation listener";
            _activateThread.Start();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.ApplyWindowChrome(Handle, _dark);
            MeasureFrameInsets();
            UpdateMaximizedBounds();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.Style |= 0x00020000; // WS_MINIMIZEBOX
                cp.Style |= 0x00010000; // WS_MAXIMIZEBOX
                cp.Style |= 0x00040000; // WS_THICKFRAME
                cp.Style |= 0x00080000; // WS_SYSMENU
                return cp;
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutContent();
        }

        private void LayoutContent()
        {
            if (_web == null || _titleBar == null) return;
            int barHeight = _titleBar.Height;
            int contentHeight = Math.Max(0, ClientSize.Height - barHeight);
            Rectangle webBounds = new Rectangle(0, barHeight, ClientSize.Width, contentHeight);
            Rectangle barBounds = new Rectangle(0, 0, ClientSize.Width, barHeight);
            if (_web.Bounds != webBounds) _web.Bounds = webBounds;
            if (_titleBar.Bounds != barBounds) _titleBar.Bounds = barBounds;
        }

        internal void UpdateMaximizedBounds()
        {
            if (Handle == IntPtr.Zero) return;
            if (WindowState == FormWindowState.Normal)
            {
                MeasureFrameInsets();
            }
            MaximizedBounds = GetMaximizedOuterBounds();
        }

        private void MeasureFrameInsets()
        {
            try
            {
                RECT window;
                RECT client;
                POINT origin = new POINT();
                if (!GetWindowRect(Handle, out window)) return;
                if (!GetClientRect(Handle, out client)) return;
                if (!ClientToScreen(Handle, ref origin)) return;
                _frameLeft = Math.Max(0, Math.Min(32, origin.X - window.Left));
                _frameTop = Math.Max(0, Math.Min(32, origin.Y - window.Top));
                _frameRight = Math.Max(0, Math.Min(32, window.Right - (origin.X + client.Right)));
                _frameBottom = Math.Max(0, Math.Min(32, window.Bottom - (origin.Y + client.Bottom)));
            }
            catch
            {
            }
        }

        private Rectangle GetMaximizedOuterBounds()
        {
            Rectangle working = Screen.FromHandle(Handle).WorkingArea;
            return new Rectangle(
                working.Left - _frameLeft,
                working.Top - _frameTop,
                working.Width + _frameLeft + _frameRight,
                working.Height + _frameTop + _frameBottom);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_SYSCOMMAND &&
                (((int)m.WParam) & 0xFFF0) == NativeMethods.SC_MAXIMIZE)
            {
                UpdateMaximizedBounds();
            }
            base.WndProc(ref m);
            if (!_clampingMaximized && WindowState == FormWindowState.Maximized &&
                (m.Msg == WM_SIZE || m.Msg == WM_WINDOWPOSCHANGED))
            {
                Rectangle maximizedBounds = GetMaximizedOuterBounds();
                if (Bounds != maximizedBounds)
                {
                    _clampingMaximized = true;
                    try
                    {
                        NativeMethods.SetWindowPos(
                            Handle,
                            IntPtr.Zero,
                            maximizedBounds.Left,
                            maximizedBounds.Top,
                            maximizedBounds.Width,
                            maximizedBounds.Height,
                            NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
                    }
                    finally
                    {
                        _clampingMaximized = false;
                    }
                }
            }
        }

        private static Icon LoadAppIcon()
        {
            try
            {
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("AppIcon.ico"))
                {
                    if (stream != null) return new Icon(stream);
                }
            }
            catch
            {
            }
            return (Icon)SystemIcons.Application.Clone();
        }

        private Color ThemeBackground()
        {
            return _dark ? Color.FromArgb(25, 26, 28) : Color.FromArgb(244, 245, 247);
        }

        private static float GetSystemScale()
        {
            try
            {
                using (Graphics graphics = Graphics.FromHwnd(IntPtr.Zero))
                {
                    float scale = graphics.DpiX / 96f;
                    return scale < 1f ? 1f : scale;
                }
            }
            catch
            {
                return 1f;
            }
        }

        private void ApplyInitialPlacement()
        {
            Rectangle working = Screen.PrimaryScreen.WorkingArea;
            bool restored = false;
            WindowSettings window = _settings.Window;
            if (window.HasBounds && window.Width >= 480 && window.Height >= 360)
            {
                Rectangle candidate = new Rectangle(window.X, window.Y, window.Width, window.Height);
                for (int i = 0; i < Screen.AllScreens.Length; i++)
                {
                    if (Screen.AllScreens[i].WorkingArea.IntersectsWith(candidate))
                    {
                        restored = true;
                        break;
                    }
                }
                if (restored)
                {
                    Rectangle area = Screen.FromRectangle(candidate).WorkingArea;
                    int width = Math.Min(candidate.Width, area.Width);
                    int height = Math.Min(candidate.Height, area.Height);
                    int x = Math.Max(area.Left, Math.Min(candidate.X, area.Right - width));
                    int y = Math.Max(area.Top, Math.Min(candidate.Y, area.Bottom - height));
                    candidate = new Rectangle(x, y, width, height);
                    StartPosition = FormStartPosition.Manual;
                    Bounds = candidate;
                }
            }
            if (!restored)
            {
                int minWidth = (int)Math.Round(760 * _scale);
                int minHeight = (int)Math.Round(520 * _scale);
                int marginX = (int)Math.Round(60 * _scale);
                int marginY = (int)Math.Round(40 * _scale);
                int width = Math.Min((int)Math.Round(1280 * _scale), Math.Max(minWidth, working.Width - marginX * 2));
                int height = Math.Min((int)Math.Round(840 * _scale), Math.Max(minHeight, working.Height - marginY * 2));
                width = Math.Min(width, Math.Max(200, working.Width - 16));
                height = Math.Min(height, Math.Max(200, working.Height - 16));
                StartPosition = FormStartPosition.Manual;
                Size = new Size(width, height);
                Location = new Point(
                    working.Left + Math.Max(0, (working.Width - width) / 2),
                    working.Top + Math.Max(0, (working.Height - height) / 2));
            }
        }

        private void BuildTray()
        {
            _trayMenu = new ContextMenuStrip();

            ToolStripMenuItem showItem = new ToolStripMenuItem("显示 DSH");
            showItem.Font = new Font(showItem.Font, FontStyle.Bold);
            showItem.Click += delegate { ShowAndActivate(); };

            _restartItem = new ToolStripMenuItem("重新启动 DSH");
            _restartItem.Click += delegate { RestartServer(true); };

            _browserItem = new ToolStripMenuItem("在浏览器中打开");
            _browserItem.Enabled = false;
            _browserItem.Click += delegate { OpenInBrowser(); };

            ToolStripMenuItem settingsItem = new ToolStripMenuItem("设置…");
            settingsItem.Click += delegate { OpenSettings(); };

            ToolStripMenuItem logItem = new ToolStripMenuItem("打开日志目录");
            logItem.Click += delegate { OpenLogDirectory(); };

            ToolStripMenuItem exitItem = new ToolStripMenuItem("退出");
            exitItem.Click += delegate { ExitApplication(); };

            _trayMenu.Items.Add(showItem);
            _trayMenu.Items.Add(_restartItem);
            _trayMenu.Items.Add(_browserItem);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(settingsItem);
            _trayMenu.Items.Add(logItem);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(exitItem);

            _tray = new NotifyIcon();
            _tray.Icon = _appIcon;
            _tray.Text = AppTitle;
            _tray.ContextMenuStrip = _trayMenu;
            _tray.DoubleClick += delegate { ShowAndActivate(); };
            _tray.Visible = true;
        }

        private async void OnFormLoad(object sender, EventArgs e)
        {
            // Start the WSL host immediately; WebView2 initialization below runs
            // in parallel with DSH's own startup instead of delaying it.
            StartServer();
            try
            {
                string userDataFolder = Path.Combine(Log.DataDirectory, "WebView2");
                CoreWebView2Environment environment = await CoreWebView2Environment.CreateAsync(null, userDataFolder, null);
                await _web.EnsureCoreWebView2Async(environment);

                CoreWebView2 core = _web.CoreWebView2;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.IsBuiltInErrorPageEnabled = false;
                core.Settings.AreDevToolsEnabled = true;
                core.Settings.IsZoomControlEnabled = true;
                core.Settings.IsSwipeNavigationEnabled = false;
                core.Settings.AreBrowserAcceleratorKeysEnabled = true;
                core.Settings.IsWebMessageEnabled = true;
                core.Settings.IsGeneralAutofillEnabled = false;
                core.Settings.IsPasswordAutosaveEnabled = false;

                core.NavigationStarting += OnNavigationStarting;
                core.NavigationCompleted += OnNavigationCompleted;
                core.NewWindowRequested += OnNewWindowRequested;
                core.WebMessageReceived += OnWebMessageReceived;
                core.ProcessFailed += OnProcessFailed;

                _webReady = true;
                if (!string.IsNullOrEmpty(_pendingNavigationUrl))
                {
                    string url = _pendingNavigationUrl;
                    _pendingNavigationUrl = null;
                    Log.Info("opening DSH UI in WebView2");
                    core.Navigate(url);
                }
                else if (!string.IsNullOrEmpty(_pendingFailureMessage))
                {
                    string message = _pendingFailureMessage;
                    string detail = _pendingFailureDetail;
                    _pendingFailureMessage = null;
                    _pendingFailureDetail = null;
                    ShowError("DSH 启动失败", message, detail);
                }
                else
                {
                    ShowSplash("正在通过 WSL 启动 DSH…");
                }
                if (_openSettingsOnLaunch)
                {
                    BeginInvoke((Action)OpenSettings);
                }
            }
            catch (Exception ex)
            {
                Log.Error("WebView2 initialization failed", ex);
                DialogResult open = MessageBox.Show(
                    this,
                    "无法初始化内嵌浏览器（WebView2）。\n\n请确认 Windows 已安装 Microsoft Edge WebView2 Runtime。\n\n" + ex.Message +
                    "\n\n是否打开 WebView2 下载页面？",
                    AppTitle,
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Error);
                if (open == DialogResult.Yes)
                {
                    OpenExternal("https://developer.microsoft.com/microsoft-edge/webview2/");
                }
                _exiting = true;
                Close();
            }
        }

        private void OnFormShown(object sender, EventArgs e)
        {
            if (_settings.Window.Maximized)
            {
                WindowState = FormWindowState.Maximized;
            }
        }

        private void ShowSplash(string status)
        {
            if (_web.CoreWebView2 == null) return;
            _web.CoreWebView2.NavigateToString(WebPages.Splash(status));
        }

        private void ShowError(string title, string message, string detail)
        {
            if (_web.CoreWebView2 == null)
            {
                if (!_webReady)
                {
                    _pendingNavigationUrl = null;
                    _pendingFailureMessage = message;
                    _pendingFailureDetail = detail;
                    return;
                }
                MessageBox.Show(this, message + "\n\n" + detail, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            string html = WebPages.Error(title, message, detail, !string.IsNullOrEmpty(_server.AuthUrl));
            _web.CoreWebView2.NavigateToString(html);
        }

        private void StartServer()
        {
            if (_exiting) return;
            _pendingNavigationUrl = null;
            _pendingFailureMessage = null;
            _pendingFailureDetail = null;
            _restartItem.Enabled = false;
            _browserItem.Enabled = false;
            Log.Info("starting managed DSH server");
            try
            {
                _server.Start(_settings);
            }
            catch (Exception ex)
            {
                Log.Error("StartServer threw", ex);
                    _restartItem.Enabled = true;
                ShowError("DSH 启动失败", "启动 DSH 时发生异常：" + ex.Message, "");
            }
        }

        private void OnServerUrlReady(string url)
        {
            try
            {
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke((Action)delegate { HandleServerUrlReady(url); });
            }
            catch (Exception ex)
            {
                Log.Warn("could not marshal DSH URL to the UI: " + ex.Message);
            }
        }

        private void HandleServerUrlReady(string url)
        {
            if (_exiting) return;
            _restartItem.Enabled = true;
            _browserItem.Enabled = true;
            try
            {
                Uri uri = new Uri(url);
                UpdateTrayText(uri.Port);
            }
            catch
            {
            }
            if (!_webReady || _web.CoreWebView2 == null)
            {
                _pendingNavigationUrl = url;
                Log.Info("DSH UI is ready; waiting for WebView2 initialization");
                return;
            }
            _pendingNavigationUrl = null;
            Log.Info("opening DSH UI in WebView2");
            _web.CoreWebView2.Navigate(url);
        }

        private void OnServerFailed(string message, string detail)
        {
            try
            {
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke((Action)delegate { HandleServerFailed(message, detail); });
            }
            catch (Exception ex)
            {
                Log.Warn("could not marshal DSH failure to the UI: " + ex.Message);
            }
        }

        private void HandleServerFailed(string message, string detail)
        {
            if (_exiting) return;
            _restartItem.Enabled = true;
            _browserItem.Enabled = false;
            _tray.Text = AppTitle;
            if (!_webReady || _web.CoreWebView2 == null)
            {
                _pendingNavigationUrl = null;
                _pendingFailureMessage = message;
                _pendingFailureDetail = detail;
            }
            else
            {
                ShowError("DSH 启动失败", message, detail);
            }
            if (!Visible)
            {
                _tray.ShowBalloonTip(5000, AppTitle, message, ToolTipIcon.Error);
            }
        }

        private void UpdateTrayText(int port)
        {
            string text = AppTitle + " · :" + port;
            if (text.Length > 60) text = text.Substring(0, 60);
            _tray.Text = text;
        }

        private void RestartServer(bool confirm)
        {
            if (_exiting) return;
            if (confirm)
            {
                DialogResult result = MessageBox.Show(
                    this,
                    "重新启动 DSH 会中断正在运行的任务。\n\n确定继续吗？",
                    AppTitle,
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);
                if (result != DialogResult.Yes) return;
            }
            Log.Info("restarting managed DSH server");
            _restartItem.Enabled = false;
            _browserItem.Enabled = false;
            ShowSplash("正在重新启动 DSH…");
            try
            {
                _server.Stop(3000);
            }
            catch (Exception ex)
            {
                Log.Warn("stop before restart failed: " + ex.Message);
            }
            StartServer();
        }

        private void OpenSettings()
        {
            using (SettingsDialog dialog = new SettingsDialog(_settings))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                ShellSettings next = dialog.Result;
                bool needsRestart =
                    _settings.WslDistro != next.WslDistro ||
                    _settings.StartingPort != next.StartingPort ||
                    _settings.StartCommand != next.StartCommand ||
                    _settings.StartupTimeoutSeconds != next.StartupTimeoutSeconds;

                _settings.WslDistro = next.WslDistro;
                _settings.StartingPort = next.StartingPort;
                _settings.StartCommand = next.StartCommand;
                _settings.StartupTimeoutSeconds = next.StartupTimeoutSeconds;
                _settings.CloseToTray = next.CloseToTray;
                SettingsStore.Save(_settings);
                Log.Info("settings saved" + (needsRestart ? " (restart required)" : ""));

                if (needsRestart)
                {
                    if (!_server.IsRunning)
                    {
                        RestartServer(false);
                    }
                    else
                    {
                        DialogResult restart = MessageBox.Show(
                            this,
                            "端口、发行版、启动超时或启动命令已更改，需要重新启动 DSH 才能生效。\n\n现在就重启吗？",
                            AppTitle,
                            MessageBoxButtons.YesNo,
                            MessageBoxIcon.Question);
                        if (restart == DialogResult.Yes)
                        {
                            RestartServer(false);
                        }
                    }
                }
            }
        }

        private void OpenInBrowser()
        {
            string url = _server.AuthUrl;
            if (string.IsNullOrEmpty(url))
            {
                MessageBox.Show(this, "DSH 还没有就绪，暂时没有可打开的地址。", AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            OpenExternal(url);
        }

        private static void OpenExternal(string url)
        {
            try
            {
                ProcessStartInfo info = new ProcessStartInfo();
                info.FileName = url;
                info.UseShellExecute = true;
                Process.Start(info);
            }
            catch (Exception ex)
            {
                Log.Warn("could not open external URL: " + ex.Message);
            }
        }

        private static void OpenLogDirectory()
        {
            try
            {
                Directory.CreateDirectory(Log.LogDirectory);
                ProcessStartInfo info = new ProcessStartInfo();
                info.FileName = Log.LogDirectory;
                info.UseShellExecute = true;
                Process.Start(info);
            }
            catch (Exception ex)
            {
                Log.Warn("could not open the log directory: " + ex.Message);
            }
        }

        private void OnNavigationStarting(object sender, CoreWebView2NavigationStartingEventArgs e)
        {
            if (!e.IsUserInitiated) return;
            Uri uri;
            if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out uri)) return;
            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return;
            string current = _server.AuthUrl;
            if (string.IsNullOrEmpty(current)) return;
            Uri allowed;
            if (!Uri.TryCreate(current, UriKind.Absolute, out allowed)) return;
            if (uri.Host == allowed.Host && uri.Port == allowed.Port) return;

            e.Cancel = true;
            Log.Info("opening external link in the default browser: " + uri.GetLeftPart(UriPartial.Authority));
            OpenExternal(uri.AbsoluteUri);
        }

        private void OnNewWindowRequested(object sender, CoreWebView2NewWindowRequestedEventArgs e)
        {
            Uri uri;
            if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out uri)) return;
            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return;
            string current = _server.AuthUrl;
            if (!string.IsNullOrEmpty(current))
            {
                Uri allowed;
                if (Uri.TryCreate(current, UriKind.Absolute, out allowed) &&
                    uri.Host == allowed.Host && uri.Port == allowed.Port)
                {
                    return;
                }
            }
            e.Handled = true;
            OpenExternal(uri.AbsoluteUri);
        }

        private void OnNavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            if (e.IsSuccess || _exiting) return;
            if (e.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled) return;
            Log.Warn("navigation failed: " + e.WebErrorStatus);
            if (!_server.IsRunning) return;
            ShowError("无法打开 DSH 界面", "WebView2 导航失败：" + e.WebErrorStatus + "。", "");
        }

        private void OnWebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            string message = null;
            try { message = e.TryGetWebMessageAsString(); }
            catch { }
            if (message == "retry")
            {
                RestartServer(false);
            }
            else if (message == "openlog")
            {
                OpenLogDirectory();
            }
            else if (message == "browser")
            {
                OpenInBrowser();
            }
        }

        private void OnProcessFailed(object sender, CoreWebView2ProcessFailedEventArgs e)
        {
            Log.Error("WebView2 process failed: " + e.ProcessFailedKind);
            if (_exiting) return;
            if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
            {
                MessageBox.Show(this, "内嵌浏览器进程已退出，请重新打开 DSH WSL Shell。", AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
                _exiting = true;
                Close();
                return;
            }
            try
            {
                if (_web.CoreWebView2 != null) _web.CoreWebView2.Reload();
            }
            catch
            {
            }
        }

        private void ShowAndActivate()
        {
            if (_exiting) return;
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized || NativeMethods.IsIconic(Handle))
            {
                NativeMethods.ShowWindow(Handle, 9);
            }
            Activate();
            try { NativeMethods.SetForegroundWindow(Handle); } catch { }
        }

        private void ActivateLoop()
        {
            WaitHandle[] handles = new WaitHandle[] { _activateEvent, _exitEvent };
            while (true)
            {
                int index;
                try
                {
                    index = WaitHandle.WaitAny(handles);
                }
                catch
                {
                    return;
                }
                if (_exiting) return;
                try
                {
                    if (IsDisposed) return;
                    if (index == 1)
                    {
                        BeginInvoke((Action)ExitApplication);
                        return;
                    }
                    BeginInvoke((Action)ShowAndActivate);
                }
                catch
                {
                    return;
                }
            }
        }

        private void ExitApplication()
        {
            _exiting = true;
            Close();
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            Log.Info("FormClosing reason=" + e.CloseReason + ", exiting=" + _exiting + ", closeToTray=" + _settings.CloseToTray);
            if (!_exiting && e.CloseReason == CloseReason.UserClosing && _settings.CloseToTray)
            {
                e.Cancel = true;
                SaveNow();
                Hide();
                Log.Info("window hidden to tray");
                if (!_settings.TrayHintShown)
                {
                    _settings.TrayHintShown = true;
                    SettingsStore.Save(_settings);
                    _tray.ShowBalloonTip(3500, AppTitle, "DSH 仍在后台运行。\n右键托盘图标可退出。", ToolTipIcon.Info);
                }
                return;
            }
            _exiting = true;
            SaveNow();
        }

        private void SaveNow()
        {
            SaveWindowPlacement();
            SettingsStore.Save(_settings);
        }

        private void SaveWindowPlacement()
        {
            Rectangle bounds;
            bool maximized;
            if (WindowState == FormWindowState.Minimized)
            {
                bounds = RestoreBounds;
                maximized = _settings.Window.Maximized;
            }
            else
            {
                maximized = WindowState == FormWindowState.Maximized;
                bounds = maximized ? RestoreBounds : Bounds;
            }
            if (bounds.Width >= 480 && bounds.Height >= 360)
            {
                _settings.Window.X = bounds.X;
                _settings.Window.Y = bounds.Y;
                _settings.Window.Width = bounds.Width;
                _settings.Window.Height = bounds.Height;
                _settings.Window.Maximized = maximized;
                _settings.Window.HasBounds = true;
            }
        }

        private void OnFormClosed(object sender, FormClosedEventArgs e)
        {
            try
            {
                _tray.Visible = false;
                _tray.Dispose();
                _trayMenu.Dispose();
            }
            catch
            {
            }
            _server.Dispose();
            try { if (_activateEvent != null) _activateEvent.Set(); } catch { }
            if (_appIcon != null) _appIcon.Dispose();
        }
    }
}
