using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace DshWslShell
{
    internal static class Program
    {
        private const string InstanceMutexName = @"Local\DshWslShell.SingleInstance";
        private const string ActivateEventName = @"Local\DshWslShell.Activate";
        private const string ExitEventName = @"Local\DshWslShell.ExitRequest";

        [STAThread]
        private static void Main(string[] args)
        {
            bool exitRequested = HasArgument(args, "--exit", "/exit");
            bool settingsRequested = HasArgument(args, "--settings", "/settings");

            bool createdNew;
            using (Mutex mutex = new Mutex(true, InstanceMutexName, out createdNew))
            {
                if (!createdNew)
                {
                    SignalExistingInstance(exitRequested);
                    return;
                }
                if (exitRequested) return;

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += OnThreadException;
                AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;

                Log.Init();
                Log.Info("DSH WSL Shell starting");

                using (EventWaitHandle activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName))
                using (EventWaitHandle exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ExitEventName))
                using (ShellForm form = new ShellForm(SettingsStore.Load(), activateEvent, exitEvent, settingsRequested))
                {
                    Application.Run(form);
                }
                Log.Info("DSH WSL Shell exiting");
            }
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

        private static void OnThreadException(object sender, ThreadExceptionEventArgs e)
        {
            Log.Error("unhandled UI exception", e.Exception);
            MessageBox.Show(
                "DSH WSL Shell 遇到未预期的错误：\n\n" + e.Exception.Message +
                "\n\n日志：" + Log.LogPath,
                "DSH WSL Shell",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }

        private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            Exception exception = e.ExceptionObject as Exception;
            Log.Error("unhandled exception", exception);
        }
    }
}
