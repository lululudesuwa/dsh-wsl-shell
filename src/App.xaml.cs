using System;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace DshWslShell
{
    public partial class App : Application
    {
        private const string InstanceMutexName = @"Local\DshWslShell.SingleInstance";
        private const string ActivateEventName = @"Local\DshWslShell.Activate";
        private const string ExitEventName = @"Local\DshWslShell.ExitRequest";

        private Mutex _mutex;
        private EventWaitHandle _activateEvent;
        private EventWaitHandle _exitEvent;
        private MainWindow _window;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            bool exitRequested = HasArgument(e.Args, "--exit", "/exit");
            bool settingsRequested = HasArgument(e.Args, "--settings", "/settings");

            bool createdNew;
            _mutex = new Mutex(true, InstanceMutexName, out createdNew);
            if (!createdNew)
            {
                SignalExistingInstance(exitRequested);
                Shutdown();
                return;
            }
            if (exitRequested)
            {
                Shutdown();
                return;
            }

            DispatcherUnhandledException += OnDispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
            SessionEnding += OnSessionEnding;

            Log.Init();
            Log.Info("DSH WSL Shell starting");

            _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
            _exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ExitEventName);
            _window = new MainWindow(SettingsStore.Load(), _activateEvent, _exitEvent, settingsRequested);
            MainWindow = _window;
            _window.Show();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            Log.Info("DSH WSL Shell exiting");
            try
            {
                if (_window != null) _window.ForceExit();
                if (_activateEvent != null) _activateEvent.Dispose();
                if (_exitEvent != null) _exitEvent.Dispose();
                if (_mutex != null)
                {
                    try { _mutex.ReleaseMutex(); } catch { }
                    _mutex.Dispose();
                }
            }
            catch
            {
            }
            base.OnExit(e);
        }

        private static bool HasArgument(string[] args, string longName, string shortName)
        {
            if (args == null) return false;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], longName, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(args[i], shortName, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static void SignalExistingInstance(bool exitRequested)
        {
            string eventName = exitRequested ? ExitEventName : ActivateEventName;
            for (int attempt = 0; attempt < 25; attempt++)
            {
                try
                {
                    using (EventWaitHandle handle = EventWaitHandle.OpenExisting(eventName))
                    {
                        handle.Set();
                        return;
                    }
                }
                catch (WaitHandleCannotBeOpenedException)
                {
                    Thread.Sleep(120);
                }
                catch
                {
                    return;
                }
            }
        }

        private void OnSessionEnding(object sender, SessionEndingCancelEventArgs e)
        {
            if (_window != null) _window.ForceExit();
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            Log.Error("unhandled UI exception", e.Exception);
            MessageBox.Show(
                "DSH WSL Shell 遇到未预期的错误：\n\n" + e.Exception.Message +
                "\n\n日志：" + Log.LogPath,
                "DSH WSL Shell",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            e.Handled = true;
        }

        private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            Log.Error("unhandled exception", e.ExceptionObject as Exception);
        }
    }
}
