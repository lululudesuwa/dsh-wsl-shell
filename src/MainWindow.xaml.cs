using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Drawing = System.Drawing;
using Rectangle = System.Drawing.Rectangle;

namespace DshWslShell
{
    public partial class MainWindow : Window
    {
        private const string AppTitle = "DSH WSL Shell";
        private const int SWP_NOZORDER = 0x0004;
        private const int SWP_NOACTIVATE = 0x0010;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

        private readonly ShellSettings _settings;
        private readonly DshServer _server;
        private readonly EventWaitHandle _activateEvent;
        private readonly EventWaitHandle _exitEvent;
        private readonly Thread _activateThread;
        private readonly Drawing.Icon _appIcon;
        private readonly bool _dark;
        private readonly bool _openSettingsOnLaunch;
        private readonly float _scale;
        private System.Windows.Forms.NotifyIcon _tray;
        private System.Windows.Forms.ContextMenuStrip _trayMenu;
        private System.Windows.Forms.ToolStripMenuItem _restartItem;
        private System.Windows.Forms.ToolStripMenuItem _browserItem;
        private IntPtr _hwnd;
        private bool _exiting;
        private bool _webReady;
        private bool _loadedOnce;
        private string _pendingNavigationUrl;
        private string _pendingFailureMessage;
        private string _pendingFailureDetail;

        public MainWindow(ShellSettings settings, EventWaitHandle activateEvent, EventWaitHandle exitEvent, bool openSettingsOnLaunch)
        {
            _settings = settings;
            _settings.Normalize();
            _activateEvent = activateEvent;
            _exitEvent = exitEvent;
            _openSettingsOnLaunch = openSettingsOnLaunch;
            _dark = NativeMethods.SystemUsesDarkTheme();
            _scale = GetSystemScale();
            _appIcon = LoadAppIcon();

            InitializeComponent();
            ApplyTheme();

            _server = new DshServer();
            _server.UrlReady += OnServerUrlReady;
            _server.Failed += OnServerFailed;

            BuildTray();

            SourceInitialized += OnSourceInitialized;
            Loaded += OnLoaded;
            Closing += OnClosing;
            Closed += OnClosed;

            _activateThread = new Thread(ActivateLoop);
            _activateThread.IsBackground = true;
            _activateThread.Name = "DSH WSL Shell activation listener";
            _activateThread.Start();
        }

        private static Drawing.Icon LoadAppIcon()
        {
            try
            {
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("AppIcon.ico"))
                {
                    if (stream != null) return new Drawing.Icon(stream);
                }
            }
            catch
            {
            }
            return (Drawing.Icon)Drawing.SystemIcons.Application.Clone();
        }

        private static float GetSystemScale()
        {
            try
            {
                using (Drawing.Graphics graphics = Drawing.Graphics.FromHwnd(IntPtr.Zero))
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

        private void ApplyTheme()
        {
            Color windowBg = _dark ? Color.FromRgb(25, 26, 28) : Color.FromRgb(244, 245, 247);

            Resources["WindowBg"] = new SolidColorBrush(windowBg);
            Background = (Brush)Resources["WindowBg"];

            try
            {
                Web.DefaultBackgroundColor = Drawing.Color.FromArgb(windowBg.R, windowBg.G, windowBg.B);
            }
            catch
            {
            }
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            NativeMethods.ApplyWindowTheme(_hwnd, _dark);
            ApplyInitialPlacement();
        }

        private void ApplyInitialPlacement()
        {
            if (_hwnd == IntPtr.Zero) return;
            Rectangle working = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
            bool restored = false;
            WindowSettings window = _settings.Window;
            if (window.HasBounds && window.Width >= 480 && window.Height >= 360)
            {
                Rectangle candidate = new Rectangle(window.X, window.Y, window.Width, window.Height);
                for (int i = 0; i < System.Windows.Forms.Screen.AllScreens.Length; i++)
                {
                    if (System.Windows.Forms.Screen.AllScreens[i].WorkingArea.IntersectsWith(candidate))
                    {
                        restored = true;
                        break;
                    }
                }
                if (restored)
                {
                    Rectangle area = System.Windows.Forms.Screen.FromRectangle(candidate).WorkingArea;
                    int width = Math.Min(candidate.Width, area.Width);
                    int height = Math.Min(candidate.Height, area.Height);
                    int x = Math.Max(area.Left, Math.Min(candidate.X, area.Right - width));
                    int y = Math.Max(area.Top, Math.Min(candidate.Y, area.Bottom - height));
                    NativeMethods.SetWindowPos(_hwnd, IntPtr.Zero, x, y, width, height, SWP_NOZORDER | SWP_NOACTIVATE);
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
                int x = working.Left + Math.Max(0, (working.Width - width) / 2);
                int y = working.Top + Math.Max(0, (working.Height - height) / 2);
                NativeMethods.SetWindowPos(_hwnd, IntPtr.Zero, x, y, width, height, SWP_NOZORDER | SWP_NOACTIVATE);
            }
        }

        private void BuildTray()
        {
            Drawing.Color surface = _dark
                ? Drawing.Color.FromArgb(32, 34, 39)
                : Drawing.Color.FromArgb(255, 255, 255);
            Drawing.Color line = _dark
                ? Drawing.Color.FromArgb(48, 52, 59)
                : Drawing.Color.FromArgb(226, 229, 233);
            Drawing.Color text = _dark
                ? Drawing.Color.FromArgb(238, 240, 243)
                : Drawing.Color.FromArgb(28, 30, 33);
            Drawing.Color muted = _dark
                ? Drawing.Color.FromArgb(152, 162, 173)
                : Drawing.Color.FromArgb(107, 114, 128);
            Drawing.Color hover = _dark
                ? Drawing.Color.FromArgb(42, 46, 53)
                : Drawing.Color.FromArgb(238, 241, 245);
            Drawing.Color pressed = _dark
                ? Drawing.Color.FromArgb(52, 58, 67)
                : Drawing.Color.FromArgb(227, 232, 238);
            Drawing.Font menuFont = new Drawing.Font(
                "Microsoft YaHei UI", 9.5f, Drawing.FontStyle.Regular, Drawing.GraphicsUnit.Point);

            _trayMenu = new System.Windows.Forms.ContextMenuStrip();
            _trayMenu.Renderer = new TrayMenuRenderer(surface, line, text, muted, hover, pressed);
            _trayMenu.BackColor = surface;
            _trayMenu.ForeColor = text;
            _trayMenu.Font = menuFont;
            _trayMenu.ShowImageMargin = false;
            _trayMenu.ShowCheckMargin = false;
            _trayMenu.Padding = new System.Windows.Forms.Padding(4, 6, 4, 6);
            _trayMenu.DropShadowEnabled = true;

            System.Windows.Forms.ToolStripMenuItem showItem = new System.Windows.Forms.ToolStripMenuItem("显示 DSH");
            showItem.Font = new Drawing.Font(menuFont, Drawing.FontStyle.Bold);
            showItem.Padding = new System.Windows.Forms.Padding(8, 4, 8, 4);
            showItem.Click += delegate { Dispatcher.BeginInvoke(new Action(ShowAndActivate)); };

            _restartItem = new System.Windows.Forms.ToolStripMenuItem("重新启动 DSH");
            _restartItem.Padding = new System.Windows.Forms.Padding(8, 4, 8, 4);
            _restartItem.Click += delegate { Dispatcher.BeginInvoke(new Action(delegate { RestartServer(true); })); };

            _browserItem = new System.Windows.Forms.ToolStripMenuItem("在浏览器中打开");
            _browserItem.Padding = new System.Windows.Forms.Padding(8, 4, 8, 4);
            _browserItem.Enabled = false;
            _browserItem.Click += delegate { Dispatcher.BeginInvoke(new Action(OpenInBrowser)); };

            System.Windows.Forms.ToolStripMenuItem settingsItem = new System.Windows.Forms.ToolStripMenuItem("设置…");
            settingsItem.Padding = new System.Windows.Forms.Padding(8, 4, 8, 4);
            settingsItem.Click += delegate { Dispatcher.BeginInvoke(new Action(OpenSettings)); };

            System.Windows.Forms.ToolStripMenuItem logItem = new System.Windows.Forms.ToolStripMenuItem("打开日志目录");
            logItem.Padding = new System.Windows.Forms.Padding(8, 4, 8, 4);
            logItem.Click += delegate { Dispatcher.BeginInvoke(new Action(OpenLogDirectory)); };

            System.Windows.Forms.ToolStripMenuItem exitItem = new System.Windows.Forms.ToolStripMenuItem("退出");
            exitItem.Padding = new System.Windows.Forms.Padding(8, 4, 8, 4);
            exitItem.Click += delegate { Dispatcher.BeginInvoke(new Action(ExitApplication)); };

            _trayMenu.Items.Add(showItem);
            _trayMenu.Items.Add(_restartItem);
            _trayMenu.Items.Add(_browserItem);
            _trayMenu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            _trayMenu.Items.Add(settingsItem);
            _trayMenu.Items.Add(logItem);
            _trayMenu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            _trayMenu.Items.Add(exitItem);

            _tray = new System.Windows.Forms.NotifyIcon();
            _tray.Icon = _appIcon;
            _tray.Text = AppTitle;
            _tray.ContextMenuStrip = _trayMenu;
            _tray.DoubleClick += delegate { Dispatcher.BeginInvoke(new Action(ShowAndActivate)); };
            _tray.Visible = true;
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (_loadedOnce) return;
            _loadedOnce = true;

            if (_settings.Window.Maximized)
            {
                WindowState = WindowState.Maximized;
            }

            // Start the WSL host immediately; WebView2 initialization runs in parallel.
            StartServer();
            try
            {
                string userDataFolder = Path.Combine(Log.DataDirectory, "WebView2");
                CoreWebView2Environment environment = await CoreWebView2Environment.CreateAsync(null, userDataFolder, null);
                await Web.EnsureCoreWebView2Async(environment);

                CoreWebView2 core = Web.CoreWebView2;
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
                    _ = Dispatcher.BeginInvoke(new Action(OpenSettings));
                }
            }
            catch (Exception ex)
            {
                Log.Error("WebView2 initialization failed", ex);
                MessageBoxResult open = MessageBox.Show(
                    this,
                    "无法初始化内嵌浏览器（WebView2）。\n\n请确认 Windows 已安装 Microsoft Edge WebView2 Runtime。\n\n" + ex.Message +
                    "\n\n是否打开 WebView2 下载页面？",
                    AppTitle,
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Error);
                if (open == MessageBoxResult.Yes)
                {
                    OpenExternal("https://developer.microsoft.com/microsoft-edge/webview2/");
                }
                _exiting = true;
                Close();
            }
        }

        private void ShowSplash(string status)
        {
            if (!_webReady || Web.CoreWebView2 == null) return;
            Web.CoreWebView2.NavigateToString(WebPages.Splash(status));
        }

        private void ShowError(string title, string message, string detail)
        {
            if (!_webReady || Web.CoreWebView2 == null)
            {
                _pendingNavigationUrl = null;
                _pendingFailureMessage = message;
                _pendingFailureDetail = detail;
                return;
            }
            string html = WebPages.Error(title, message, detail, !string.IsNullOrEmpty(_server.AuthUrl));
            Web.CoreWebView2.NavigateToString(html);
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
                if (Dispatcher.HasShutdownStarted) return;
                Dispatcher.BeginInvoke(new Action(delegate { HandleServerUrlReady(url); }));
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
            if (!_webReady || Web.CoreWebView2 == null)
            {
                _pendingNavigationUrl = url;
                Log.Info("DSH UI is ready; waiting for WebView2 initialization");
                return;
            }
            _pendingNavigationUrl = null;
            Log.Info("opening DSH UI in WebView2");
            Web.CoreWebView2.Navigate(url);
        }

        private void OnServerFailed(string message, string detail)
        {
            try
            {
                if (Dispatcher.HasShutdownStarted) return;
                Dispatcher.BeginInvoke(new Action(delegate { HandleServerFailed(message, detail); }));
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
            if (!_webReady || Web.CoreWebView2 == null)
            {
                _pendingNavigationUrl = null;
                _pendingFailureMessage = message;
                _pendingFailureDetail = detail;
            }
            else
            {
                ShowError("DSH 启动失败", message, detail);
            }
            if (!IsVisible)
            {
                _tray.ShowBalloonTip(5000, AppTitle, message, System.Windows.Forms.ToolTipIcon.Error);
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
                MessageBoxResult result = MessageBox.Show(
                    this,
                    "重新启动 DSH 会中断正在运行的任务。\n\n确定继续吗？",
                    AppTitle,
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning,
                    MessageBoxResult.No);
                if (result != MessageBoxResult.Yes) return;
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

        private sealed class Win32Owner : System.Windows.Forms.IWin32Window
        {
            private readonly IntPtr _handle;

            public Win32Owner(IntPtr handle)
            {
                _handle = handle;
            }

            public IntPtr Handle
            {
                get { return _handle; }
            }
        }

        private void OpenSettings()
        {
            using (SettingsDialog dialog = new SettingsDialog(_settings))
            {
                if (dialog.ShowDialog(new Win32Owner(_hwnd)) != System.Windows.Forms.DialogResult.OK) return;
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
                        MessageBoxResult restart = MessageBox.Show(
                            this,
                            "端口、发行版、启动超时或启动命令已更改，需要重新启动 DSH 才能生效。\n\n现在就重启吗？",
                            AppTitle,
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Question);
                        if (restart == MessageBoxResult.Yes)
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
                MessageBox.Show(this, "DSH 还没有就绪，暂时没有可打开的地址。", AppTitle, MessageBoxButton.OK, MessageBoxImage.Information);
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
                MessageBox.Show(this, "内嵌浏览器进程已退出，请重新打开 DSH WSL Shell。", AppTitle, MessageBoxButton.OK, MessageBoxImage.Error);
                _exiting = true;
                Close();
                return;
            }
            try
            {
                if (Web.CoreWebView2 != null) Web.CoreWebView2.Reload();
            }
            catch
            {
            }
        }

        private void ShowAndActivate()
        {
            if (_exiting) return;
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
            try { if (_hwnd != IntPtr.Zero) NativeMethods.SetForegroundWindow(_hwnd); } catch { }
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
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (index == 1) ExitApplication();
                        else ShowAndActivate();
                    }));
                }
                catch
                {
                    return;
                }
                if (index == 1) return;
            }
        }

        private void ExitApplication()
        {
            _exiting = true;
            Close();
        }

        public void ForceExit()
        {
            _exiting = true;
        }

        private void OnClosing(object sender, CancelEventArgs e)
        {
            Log.Info("FormClosing exiting=" + _exiting + ", closeToTray=" + _settings.CloseToTray);
            if (!_exiting && _settings.CloseToTray)
            {
                e.Cancel = true;
                SaveNow();
                Hide();
                Log.Info("window hidden to tray");
                if (!_settings.TrayHintShown)
                {
                    _settings.TrayHintShown = true;
                    SettingsStore.Save(_settings);
                    _tray.ShowBalloonTip(3500, AppTitle, "DSH 仍在后台运行。\n右键托盘图标可退出。", System.Windows.Forms.ToolTipIcon.Info);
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
            if (_hwnd == IntPtr.Zero) return;
            bool maximized = WindowState == WindowState.Maximized ||
                             (WindowState == WindowState.Minimized && _settings.Window.Maximized);
            Rectangle bounds;
            if (WindowState == WindowState.Normal)
            {
                RECT rect;
                if (!GetWindowRect(_hwnd, out rect)) return;
                bounds = new Rectangle(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
            }
            else
            {
                Rect restore = RestoreBounds;
                bounds = new Rectangle(
                    (int)Math.Round(restore.Left * _scale),
                    (int)Math.Round(restore.Top * _scale),
                    (int)Math.Round(restore.Width * _scale),
                    (int)Math.Round(restore.Height * _scale));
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

        private void OnClosed(object sender, EventArgs e)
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
            try { Web.Dispose(); } catch { }
            _server.Dispose();
            try { _activateEvent.Set(); } catch { }
            if (_appIcon != null) _appIcon.Dispose();
            if (Application.Current != null) Application.Current.Shutdown();
        }

        private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            if (radius <= 0)
            {
                path.AddRectangle(bounds);
                return path;
            }
            int diameter = radius * 2;
            if (diameter > bounds.Width) diameter = bounds.Width;
            if (diameter > bounds.Height) diameter = bounds.Height;
            Rectangle arc = new Rectangle(bounds.Location, new Drawing.Size(diameter, diameter));
            path.AddArc(arc, 180, 90);
            arc.X = bounds.Right - diameter;
            path.AddArc(arc, 270, 90);
            arc.Y = bounds.Bottom - diameter;
            path.AddArc(arc, 0, 90);
            arc.X = bounds.Left;
            path.AddArc(arc, 90, 90);
            path.CloseFigure();
            return path;
        }

        private sealed class TrayColorTable : System.Windows.Forms.ProfessionalColorTable
        {
            private readonly Drawing.Color _surface;
            private readonly Drawing.Color _line;
            private readonly Drawing.Color _hover;
            private readonly Drawing.Color _pressed;

            public TrayColorTable(Drawing.Color surface, Drawing.Color line, Drawing.Color hover, Drawing.Color pressed)
            {
                _surface = surface;
                _line = line;
                _hover = hover;
                _pressed = pressed;
                UseSystemColors = false;
            }

            public override Drawing.Color MenuBorder { get { return _line; } }
            public override Drawing.Color MenuItemBorder { get { return _hover; } }
            public override Drawing.Color MenuItemSelected { get { return _hover; } }
            public override Drawing.Color MenuItemSelectedGradientBegin { get { return _hover; } }
            public override Drawing.Color MenuItemSelectedGradientEnd { get { return _hover; } }
            public override Drawing.Color MenuItemPressedGradientBegin { get { return _pressed; } }
            public override Drawing.Color MenuItemPressedGradientEnd { get { return _pressed; } }
            public override Drawing.Color ToolStripDropDownBackground { get { return _surface; } }
            public override Drawing.Color ImageMarginGradientBegin { get { return _surface; } }
            public override Drawing.Color ImageMarginGradientMiddle { get { return _surface; } }
            public override Drawing.Color ImageMarginGradientEnd { get { return _surface; } }
            public override Drawing.Color SeparatorDark { get { return _line; } }
            public override Drawing.Color SeparatorLight { get { return _line; } }
            public override Drawing.Color GripDark { get { return _surface; } }
            public override Drawing.Color GripLight { get { return _surface; } }
            public override Drawing.Color ToolStripBorder { get { return _line; } }
        }

        private sealed class TrayMenuRenderer : System.Windows.Forms.ToolStripProfessionalRenderer
        {
            private readonly Drawing.Color _surface;
            private readonly Drawing.Color _line;
            private readonly Drawing.Color _text;
            private readonly Drawing.Color _muted;
            private readonly Drawing.Color _hover;
            private readonly Drawing.Color _pressed;

            public TrayMenuRenderer(
                Drawing.Color surface, Drawing.Color line, Drawing.Color text,
                Drawing.Color muted, Drawing.Color hover, Drawing.Color pressed)
                : base(new TrayColorTable(surface, line, hover, pressed))
            {
                _surface = surface;
                _line = line;
                _text = text;
                _muted = muted;
                _hover = hover;
                _pressed = pressed;
            }

            protected override void OnRenderToolStripBackground(System.Windows.Forms.ToolStripRenderEventArgs e)
            {
                e.Graphics.Clear(_surface);
            }

            protected override void OnRenderToolStripBorder(System.Windows.Forms.ToolStripRenderEventArgs e)
            {
                Rectangle rect = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
                using (Drawing.Pen pen = new Drawing.Pen(_line))
                {
                    e.Graphics.DrawRectangle(pen, rect);
                }
            }

            protected override void OnRenderMenuItemBackground(System.Windows.Forms.ToolStripItemRenderEventArgs e)
            {
                if (!e.Item.Selected && !e.Item.Pressed) return;
                Drawing.Color fill = e.Item.Pressed ? _pressed : _hover;
                Rectangle rect = new Rectangle(3, 1, Math.Max(0, e.Item.Width - 6), Math.Max(0, e.Item.Height - 2));
                using (GraphicsPath path = RoundedRect(rect, 4))
                using (Drawing.SolidBrush brush = new Drawing.SolidBrush(fill))
                {
                    e.Graphics.FillPath(brush, path);
                }
            }

            protected override void OnRenderItemText(System.Windows.Forms.ToolStripItemTextRenderEventArgs e)
            {
                e.TextColor = e.Item.Enabled ? _text : _muted;
                base.OnRenderItemText(e);
            }

            protected override void OnRenderSeparator(System.Windows.Forms.ToolStripSeparatorRenderEventArgs e)
            {
                int y = e.Item.Height / 2;
                using (Drawing.Pen pen = new Drawing.Pen(_line))
                {
                    e.Graphics.DrawLine(pen, 8, y, Math.Max(8, e.Item.Width - 8), y);
                }
            }
        }

    }
}
