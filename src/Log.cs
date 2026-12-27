using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace DshWslShell
{
    internal static class Log
    {
        private static readonly object Gate = new object();
        private static string _path;
        private static bool _ready;

        public static string DataDirectory
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "DSH WSL Shell");
            }
        }

        public static string LogDirectory
        {
            get { return Path.Combine(DataDirectory, "logs"); }
        }

        public static string LogPath
        {
            get { return Path.Combine(LogDirectory, "shell.log"); }
        }

        public static void Init()
        {
            try
            {
                Directory.CreateDirectory(LogDirectory);
                RollIfNeeded();
                _path = LogPath;
                _ready = true;
            }
            catch
            {
                _ready = false;
            }
        }

        private static void RollIfNeeded()
        {
            try
            {
                FileInfo info = new FileInfo(LogPath);
                if (info.Exists && info.Length > 2 * 1024 * 1024)
                {
                    string old = LogPath + ".1";
                    if (File.Exists(old)) File.Delete(old);
                    File.Move(LogPath, old);
                }
            }
            catch
            {
            }
        }

        public static void Info(string message)
        {
            Write("INFO", message);
        }

        public static void Warn(string message)
        {
            Write("WARN", message);
        }

        public static void Error(string message)
        {
            Write("ERROR", message);
        }

        public static void Error(string message, Exception exception)
        {
            Write("ERROR", message + (exception == null ? "" : " :: " + exception));
        }

        private static void Write(string level, string message)
        {
            if (!_ready) return;
            lock (Gate)
            {
                try
                {
                    string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") +
                                  " [" + level + "] " + (message ?? "") +
                                  Environment.NewLine;
                    File.AppendAllText(_path, line, new UTF8Encoding(false));
                }
                catch
                {
                }
            }
        }

        /// <summary>Hide launch tokens before text reaches the log, the UI, or a dialog.</summary>
        public static string Redact(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            return Regex.Replace(text, @"([?&]token=)[^&\s""'<>]+", "$1<redacted>");
        }
    }
}
