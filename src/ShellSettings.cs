using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace DshWslShell
{
    [DataContract]
    public sealed class WindowSettings
    {
        [DataMember(Name = "x")] public int X { get; set; }
        [DataMember(Name = "y")] public int Y { get; set; }
        [DataMember(Name = "width")] public int Width { get; set; }
        [DataMember(Name = "height")] public int Height { get; set; }
        [DataMember(Name = "maximized")] public bool Maximized { get; set; }
        [DataMember(Name = "hasBounds")] public bool HasBounds { get; set; }

        public WindowSettings()
        {
            Width = 1280;
            Height = 840;
        }

        public void Normalize()
        {
            if (Width < 480) Width = 1280;
            if (Height < 360) Height = 840;
        }
    }

    [DataContract]
    public sealed class ShellSettings
    {
        public const string DefaultCommand = "dsh web --no-open --port {port}";

        [DataMember(Name = "wslDistro")] public string WslDistro { get; set; }
        [DataMember(Name = "startingPort")] public int StartingPort { get; set; }
        [DataMember(Name = "startCommand")] public string StartCommand { get; set; }
        [DataMember(Name = "startupTimeoutSeconds")] public int StartupTimeoutSeconds { get; set; }
        [DataMember(Name = "closeToTray")] public bool CloseToTray { get; set; }
        [DataMember(Name = "trayHintShown")] public bool TrayHintShown { get; set; }
        [DataMember(Name = "window")] public WindowSettings Window { get; set; }

        public ShellSettings()
        {
            WslDistro = "";
            StartingPort = 3080;
            StartCommand = DefaultCommand;
            StartupTimeoutSeconds = 180;
            CloseToTray = true;
            TrayHintShown = false;
            Window = new WindowSettings();
        }

        public void Normalize()
        {
            if (WslDistro == null) WslDistro = "";
            WslDistro = WslDistro.Trim();
            if (StartingPort < 0 || StartingPort > 65535) StartingPort = 3080;
            if (string.IsNullOrWhiteSpace(StartCommand)) StartCommand = DefaultCommand;
            if (StartupTimeoutSeconds < 10) StartupTimeoutSeconds = 10;
            if (StartupTimeoutSeconds > 3600) StartupTimeoutSeconds = 3600;
            if (Window == null) Window = new WindowSettings();
            Window.Normalize();
        }

        public ShellSettings Clone()
        {
            ShellSettings copy = new ShellSettings();
            copy.WslDistro = WslDistro;
            copy.StartingPort = StartingPort;
            copy.StartCommand = StartCommand;
            copy.StartupTimeoutSeconds = StartupTimeoutSeconds;
            copy.CloseToTray = CloseToTray;
            copy.TrayHintShown = TrayHintShown;
            copy.Window = new WindowSettings();
            copy.Window.X = Window.X;
            copy.Window.Y = Window.Y;
            copy.Window.Width = Window.Width;
            copy.Window.Height = Window.Height;
            copy.Window.Maximized = Window.Maximized;
            copy.Window.HasBounds = Window.HasBounds;
            return copy;
        }
    }

    internal static class SettingsStore
    {
        public static string FilePath
        {
            get { return Path.Combine(Log.DataDirectory, "settings.json"); }
        }

        public static ShellSettings Load()
        {
            ShellSettings settings = null;
            try
            {
                if (File.Exists(FilePath))
                {
                    DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(ShellSettings));
                    using (FileStream stream = File.OpenRead(FilePath))
                    {
                        settings = serializer.ReadObject(stream) as ShellSettings;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warn("could not read settings, using defaults: " + ex.Message);
            }
            if (settings == null) settings = new ShellSettings();
            settings.Normalize();
            return settings;
        }

        public static void Save(ShellSettings settings)
        {
            try
            {
                Directory.CreateDirectory(Log.DataDirectory);
                DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(ShellSettings));
                byte[] bytes;
                using (MemoryStream stream = new MemoryStream())
                {
                    serializer.WriteObject(stream, settings);
                    bytes = stream.ToArray();
                }
                File.WriteAllBytes(FilePath, bytes);
            }
            catch (Exception ex)
            {
                Log.Warn("could not save settings: " + ex.Message);
            }
        }
    }
}
