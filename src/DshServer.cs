using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace DshWslShell
{
    /// <summary>
    /// Owns one DSH Web host inside WSL. The launch script reports its PID and
    /// `dsh web` prints a per-process login URL; that URL is kept in memory only.
    /// </summary>
    internal sealed class DshServer : IDisposable
    {
        private const string PidPrefix = "DSH_SHELL_PID=";
        private const string Marker = "DSH_WSL_SHELL_INSTANCE=1";
        private const int TailLimit = 6000;
        private static readonly Regex UrlRegex = new Regex(@"https?://[^\s""'<>]+", RegexOptions.Compiled);
        private static readonly Regex AnsiRegex = new Regex(@"\x1B\[[0-9;?]*[ -/]*[@-~]|\x1B\][^\x07]*(?:\x07|\x1B\\)", RegexOptions.Compiled);

        private readonly object _gate = new object();
        private Process _process;
        private int _pid;
        private int _timeoutSeconds;
        private int _generation;
        private string _distro = "";
        private string _authUrl;
        private StringBuilder _tail = new StringBuilder();
        private Timer _timeoutTimer;
        private volatile bool _stopping;
        private volatile bool _disposed;
        private bool _urlRaised;

        /// <summary>Raised with the authenticated URL once the DSH Web host is ready.</summary>
        public event Action<string> UrlReady;

        /// <summary>Raised with a user-facing message and diagnostic output.</summary>
        public event Action<string, string> Failed;

        private static string WslExe
        {
            get { return Path.Combine(Environment.SystemDirectory, "wsl.exe"); }
        }

        public bool IsRunning
        {
            get
            {
                lock (_gate)
                {
                    try { return _process != null && !_process.HasExited; }
                    catch { return false; }
                }
            }
        }

        public string AuthUrl
        {
            get { lock (_gate) { return _authUrl; } }
        }

        public void Start(ShellSettings settings)
        {
            if (_disposed) return;
            Stop(2500);

            int generation;
            lock (_gate)
            {
                generation = ++_generation;
                _stopping = false;
                _urlRaised = false;
                _authUrl = null;
                _pid = 0;
                _tail = new StringBuilder();
                _distro = settings.WslDistro ?? "";
                _timeoutSeconds = settings.StartupTimeoutSeconds;
            }

            string script = BuildStartScript(settings);
            string bashCommand = BashPipe(script);
            Log.Info("starting DSH web in WSL" + (string.IsNullOrEmpty(_distro) ? "" : " (distro: " + _distro + ")"));

            Process proc = new Process();
            try
            {
                proc.StartInfo = CreateWslStartInfo(_distro, "bash", "-lc", bashCommand);
                proc.EnableRaisingEvents = true;
                proc.OutputDataReceived += OnOutputData;
                proc.ErrorDataReceived += OnErrorData;
                proc.Exited += OnProcessExited;
                lock (_gate) { _process = proc; }
                proc.Start();
                try { proc.StandardInput.Close(); } catch { }
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                _timeoutTimer = new Timer(OnStartupTimeout, generation, Math.Max(10, _timeoutSeconds) * 1000, Timeout.Infinite);
                Log.Info("wsl.exe launcher pid " + proc.Id + ", startup timeout " + _timeoutSeconds + "s");
            }
            catch (Exception ex)
            {
                Log.Error("failed to launch wsl.exe", ex);
                lock (_gate)
                {
                    if (ReferenceEquals(_process, proc)) _process = null;
                }
                try { proc.Dispose(); } catch { }
                RaiseFailed("无法启动 WSL 进程：" + ex.Message, "");
            }
        }

        /// <summary>Stop the owned DSH host. Signals are sent inside WSL by PID.</summary>
        public void Stop(int graceMilliseconds)
        {
            Process proc;
            int pid;
            string distro;
            lock (_gate)
            {
                _stopping = true;
                proc = _process;
                pid = _pid;
                distro = _distro;
                _process = null;
                _pid = 0;
                _urlRaised = false;
                _authUrl = null;
                if (_timeoutTimer != null)
                {
                    _timeoutTimer.Dispose();
                    _timeoutTimer = null;
                }
            }

            if (proc == null && pid <= 1) return;

            try
            {
                if (proc != null)
                {
                    try
                    {
                        proc.OutputDataReceived -= OnOutputData;
                        proc.ErrorDataReceived -= OnErrorData;
                        proc.Exited -= OnProcessExited;
                    }
                    catch
                    {
                    }
                }

                if (pid > 1)
                {
                    SendSignal(distro, pid, "INT");
                    if (WaitForExit(proc, Math.Max(200, graceMilliseconds)))
                    {
                        Log.Info("DSH stopped gracefully");
                        return;
                    }
                    SendSignal(distro, pid, "TERM");
                    if (WaitForExit(proc, 1500))
                    {
                        Log.Info("DSH stopped after TERM");
                        return;
                    }
                    SendSignal(distro, pid, "KILL");
                    if (WaitForExit(proc, 1000))
                    {
                        Log.Info("DSH killed");
                        return;
                    }
                }

                if (proc != null)
                {
                    try { if (!proc.HasExited) proc.Kill(); } catch { }
                    WaitForExit(proc, 1000);
                }
                Log.Info("DSH stop finished");
            }
            finally
            {
                if (proc != null)
                {
                    try { proc.Dispose(); } catch { }
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Stop(3000);
        }

        private static bool WaitForExit(Process proc, int milliseconds)
        {
            if (proc == null) return true;
            try { return proc.WaitForExit(milliseconds); }
            catch { return true; }
        }

        private void SendSignal(string distro, int pid, string signal)
        {
            try
            {
                string script =
                    "p=" + pid + "; if [ -r /proc/$p/cmdline ] && grep -qa dsh /proc/$p/cmdline; " +
                    "then kill -" + signal + " $p 2>/dev/null; fi";
                RunBash(distro, script, 5000);
            }
            catch (Exception ex)
            {
                Log.Warn("failed to send " + signal + " to DSH pid " + pid + ": " + ex.Message);
            }
        }

        private static void RunBash(string distro, string script, int timeoutMilliseconds)
        {
            using (Process p = new Process())
            {
                p.StartInfo = CreateWslStartInfo(distro, "bash", "-lc", BashPipe(script));
                p.Start();
                try { p.StandardInput.Close(); } catch { }
                Task<string> output = p.StandardOutput.ReadToEndAsync();
                Task<string> error = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(timeoutMilliseconds))
                {
                    try { p.Kill(); } catch { }
                }
                try { Task.WaitAll(new Task[] { output, error }, 1000); } catch { }
            }
        }

        private void OnOutputData(object sender, DataReceivedEventArgs e)
        {
            if (e.Data == null) return;
            Process proc = sender as Process;
            string line = StripAnsi(e.Data);
            string redacted = Log.Redact(line);
            AppendTail(redacted);
            Log.Info("dsh: " + redacted);
            HandleLine(proc, line);
        }

        private void OnErrorData(object sender, DataReceivedEventArgs e)
        {
            if (e.Data == null) return;
            string line = StripAnsi(e.Data);
            string redacted = Log.Redact(line);
            AppendTail(redacted);
            Log.Info("dsh[stderr]: " + redacted);
        }

        private void HandleLine(Process proc, string line)
        {
            if (line.StartsWith(PidPrefix, StringComparison.Ordinal))
            {
                int pid;
                if (int.TryParse(line.Substring(PidPrefix.Length).Trim(), out pid) && pid > 1)
                {
                    lock (_gate)
                    {
                        if (ReferenceEquals(proc, _process)) _pid = pid;
                    }
                    Log.Info("DSH host pid " + pid);
                }
                return;
            }

            if (line.IndexOf("token=", StringComparison.OrdinalIgnoreCase) < 0) return;
            Match match = UrlRegex.Match(line);
            if (!match.Success) return;

            string candidate = match.Value.TrimEnd('.', ',', ')', ']', ';', '"', '\'');
            Uri uri;
            if (!Uri.TryCreate(candidate, UriKind.Absolute, out uri)) return;
            if (string.IsNullOrEmpty(uri.Query) ||
                uri.Query.IndexOf("token=", StringComparison.OrdinalIgnoreCase) < 0) return;

            bool raise = false;
            lock (_gate)
            {
                if (!_stopping && !_urlRaised && ReferenceEquals(proc, _process))
                {
                    _urlRaised = true;
                    _authUrl = uri.AbsoluteUri;
                    raise = true;
                }
            }

            if (!raise) return;
            Log.Info("DSH web is ready on port " + uri.Port);
            DisposeTimer();
            Action<string> handler = UrlReady;
            if (handler != null) handler(uri.AbsoluteUri);
        }

        private void OnProcessExited(object sender, EventArgs e)
        {
            Process proc = sender as Process;
            if (proc == null) return;

            lock (_gate)
            {
                if (!ReferenceEquals(proc, _process)) return;
                if (_stopping || _disposed) return;
            }

            try { proc.WaitForExit(1000); } catch { }

            int exitCode = -1;
            try { exitCode = proc.ExitCode; } catch { }

            bool ready;
            bool expected;
            lock (_gate)
            {
                expected = _stopping || _disposed;
                ready = _urlRaised;
                if (ReferenceEquals(proc, _process))
                {
                    _process = null;
                    _pid = 0;
                    _authUrl = null;
                }
            }
            if (expected) return;

            DisposeTimer();
            string message = ready
                ? "DSH 已退出（退出码 " + exitCode + "）。"
                : "DSH 在就绪前退出（退出码 " + exitCode + "）。";
            Log.Warn(message);
            RaiseFailed(message, GetTail());
        }

        private void OnStartupTimeout(object state)
        {
            int generation = (int)state;
            bool stillWaiting;
            int seconds;
            lock (_gate)
            {
                stillWaiting = generation == _generation && !_stopping && !_disposed &&
                               !_urlRaised && _process != null;
                seconds = _timeoutSeconds;
            }
            if (!stillWaiting) return;

            Log.Warn("DSH startup timed out after " + seconds + "s");
            string tail = GetTail();
            Stop(1500);

            lock (_gate)
            {
                if (generation != _generation || _disposed) return;
            }
            RaiseFailed("启动超时：在 " + seconds + " 秒内没有等到 DSH Web 的就绪地址。", tail);
        }

        private void DisposeTimer()
        {
            lock (_gate)
            {
                if (_timeoutTimer != null)
                {
                    _timeoutTimer.Dispose();
                    _timeoutTimer = null;
                }
            }
        }

        private void AppendTail(string line)
        {
            lock (_gate)
            {
                _tail.AppendLine(line);
                if (_tail.Length > TailLimit)
                {
                    _tail.Remove(0, _tail.Length - TailLimit);
                }
            }
        }

        private string GetTail()
        {
            lock (_gate)
            {
                return _tail.ToString();
            }
        }

        private void RaiseFailed(string message, string detail)
        {
            Action<string, string> handler = Failed;
            if (handler != null) handler(message, detail ?? "");
        }

        private static string StripAnsi(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf('\u001b') < 0) return text;
            return AnsiRegex.Replace(text, "");
        }

        private static string BashPipe(string script)
        {
            script = script.Replace("\r\n", "\n").Replace('\r', '\n');
            byte[] bytes = Encoding.UTF8.GetBytes(script);
            return "echo " + Convert.ToBase64String(bytes) + " | base64 -d | bash";
        }

        private static string BuildStartScript(ShellSettings settings)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("cd \"$HOME\" 2>/dev/null || cd /");
            sb.AppendLine("export PATH=\"$HOME/.local/bin:$HOME/bin:$PATH\"");
            sb.AppendLine("# GUI launches do not inherit an interactive shell's nvm PATH.");
            sb.AppendLine("if ! command -v dsh >/dev/null 2>&1; then");
            sb.AppendLine("  [ -s \"$HOME/.nvm/nvm.sh\" ] && . \"$HOME/.nvm/nvm.sh\" >/dev/null 2>&1");
            sb.AppendLine("fi");
            sb.AppendLine("if ! command -v dsh >/dev/null 2>&1; then");
            sb.AppendLine("  for nvmdir in \"$HOME\"/.nvm/versions/node/*; do");
            sb.AppendLine("    [ -x \"$nvmdir/bin/dsh\" ] && export PATH=\"$nvmdir/bin:$PATH\"");
            sb.AppendLine("  done");
            sb.AppendLine("fi");
            sb.AppendLine("# Stop previous DSH Web hosts owned by this shell (crash/restart leftovers).");
            AppendCleanupScript(sb);
            sb.AppendLine("export " + Marker);
            sb.AppendLine("echo \"" + PidPrefix + "$$\"");

            string command = settings.StartCommand ?? ShellSettings.DefaultCommand;
            bool usesPort = command.IndexOf("{port}", StringComparison.Ordinal) >= 0;
            if (usesPort && settings.StartingPort > 0)
            {
                List<int> candidates = BuildPortCandidates(settings.StartingPort);
                if (candidates.Count == 0)
                {
                    sb.AppendLine("echo \"dsh-wsl-shell: no free port candidate found\" >&2");
                    sb.AppendLine("exit 12");
                    return sb.ToString();
                }
                string[] strings = new string[candidates.Count];
                for (int i = 0; i < candidates.Count; i++) strings[i] = candidates[i].ToString();
                sb.AppendLine("chosen=\"\"");
                sb.AppendLine("for p in " + string.Join(" ", strings) + "; do");
                sb.AppendLine("  if ! (exec 3<>/dev/tcp/127.0.0.1/$p) 2>/dev/null; then chosen=$p; break; fi");
                sb.AppendLine("done");
                sb.AppendLine("if [ -z \"$chosen\" ]; then echo \"dsh-wsl-shell: every candidate port is busy in WSL\" >&2; exit 12; fi");
                sb.AppendLine("echo \"dsh-wsl-shell: using port $chosen\" >&2");
                command = command.Replace("{port}", "${chosen}");
            }
            else
            {
                command = command.Replace("{port}", "0");
            }
            sb.AppendLine("exec " + command);
            return sb.ToString();
        }

        private static void AppendCleanupScript(StringBuilder sb)
        {
            sb.AppendLine("old_pids=()");
            sb.AppendLine("for d in /proc/[0-9]*; do");
            sb.AppendLine("  [ -O \"$d\" ] || continue");
            sb.AppendLine("  [ -r \"$d/environ\" ] || continue");
            sb.AppendLine("  { tr '\\0' '\\n' < \"$d/environ\"; } 2>/dev/null | grep -qx '" + Marker + "' || continue");
            sb.AppendLine("  cmd=$({ tr '\\0' ' ' < \"$d/cmdline\"; } 2>/dev/null)");
            sb.AppendLine("  case \"$cmd\" in *\"bin/dsh web\"*) old_pids+=(\"${d#/proc/}\") ;; esac");
            sb.AppendLine("done");
            sb.AppendLine("if [ ${#old_pids[@]} -gt 0 ]; then");
            sb.AppendLine("  for p in \"${old_pids[@]}\"; do kill -INT \"$p\" 2>/dev/null || true; done");
            sb.AppendLine("  sleep 0.2");
            sb.AppendLine("  for p in \"${old_pids[@]}\"; do");
            sb.AppendLine("    if [ -r \"/proc/$p/environ\" ] && { tr '\\0' '\\n' < \"/proc/$p/environ\"; } 2>/dev/null | grep -qx '" + Marker + "' && { tr '\\0' ' ' < \"/proc/$p/cmdline\"; } 2>/dev/null | grep -q 'bin/dsh web'; then");
            sb.AppendLine("      kill -KILL \"$p\" 2>/dev/null || true");
            sb.AppendLine("    fi");
            sb.AppendLine("  done");
            sb.AppendLine("  sleep 0.2");
            sb.AppendLine("fi");
        }

        private static List<int> BuildPortCandidates(int startingPort)
        {
            List<int> candidates = new List<int>();
            int limit = Math.Min(65535, startingPort + 63);
            for (int port = startingPort; port <= limit && candidates.Count < 20; port++)
            {
                if (IsPortFreeOnWindows(port)) candidates.Add(port);
            }
            return candidates;
        }

        private static bool IsPortFreeOnWindows(int port)
        {
            if (!CanBind(IPAddress.Loopback, port)) return false;
            if (Socket.OSSupportsIPv6 && !CanBind(IPAddress.IPv6Loopback, port)) return false;
            return true;
        }

        private static bool CanBind(IPAddress address, int port)
        {
            TcpListener listener = null;
            try
            {
                listener = new TcpListener(address, port);
                listener.Start();
                return true;
            }
            catch (SocketException)
            {
                return false;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (listener != null)
                {
                    try { listener.Stop(); } catch { }
                }
            }
        }

        private static ProcessStartInfo CreateWslStartInfo(string distro, params string[] wslArguments)
        {
            StringBuilder arguments = new StringBuilder();
            if (!string.IsNullOrEmpty(distro))
            {
                arguments.Append("-d ").Append(QuoteArgument(distro)).Append(" ");
            }
            arguments.Append("--");
            for (int i = 0; i < wslArguments.Length; i++)
            {
                arguments.Append(" ").Append(QuoteArgument(wslArguments[i]));
            }

            ProcessStartInfo info = new ProcessStartInfo();
            info.FileName = WslExe;
            info.Arguments = arguments.ToString();
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.WindowStyle = ProcessWindowStyle.Hidden;
            info.RedirectStandardInput = true;
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            info.StandardOutputEncoding = Encoding.UTF8;
            info.StandardErrorEncoding = Encoding.UTF8;
            // Keep wsl.exe's own diagnostics in UTF-8 instead of UTF-16LE.
            info.EnvironmentVariables["WSL_UTF8"] = "1";
            return info;
        }

        /// <summary>Quote one argument for the Windows command-line parser.</summary>
        private static string QuoteArgument(string argument)
        {
            if (argument == null) return "\"\"";
            if (argument.Length > 0 && argument.IndexOfAny(new char[] { ' ', '\t', '"' }) < 0)
            {
                return argument;
            }
            StringBuilder sb = new StringBuilder();
            sb.Append('"');
            int backslashes = 0;
            for (int i = 0; i < argument.Length; i++)
            {
                char c = argument[i];
                if (c == '\\')
                {
                    backslashes++;
                }
                else if (c == '"')
                {
                    sb.Append('\\', backslashes * 2 + 1);
                    sb.Append('"');
                    backslashes = 0;
                }
                else
                {
                    if (backslashes > 0)
                    {
                        sb.Append('\\', backslashes);
                        backslashes = 0;
                    }
                    sb.Append(c);
                }
            }
            sb.Append('\\', backslashes * 2);
            sb.Append('"');
            return sb.ToString();
        }
    }
}
