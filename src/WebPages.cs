using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;

namespace DshWslShell
{
    /// <summary>Local pages shown before DSH is ready or when it fails to start.</summary>
    internal static class WebPages
    {
        private static readonly object Gate = new object();
        private static string _splash;
        private static string _error;
        private static string _iconDataUri;

        public static string Splash(string status)
        {
            string template = GetTemplate("Splash.html", ref _splash);
            return template
                .Replace("{{STATUS}}", Encode(status))
                .Replace("{{ICON}}", GetIconDataUri());
        }

        public static string Error(string title, string message, string detail, bool canOpenBrowser)
        {
            string template = GetTemplate("Error.html", ref _error);
            template = template.Replace("{{BROWSER_BUTTON}}", canOpenBrowser
                ? "<button id=\"browser\" type=\"button\">在浏览器中打开</button>"
                : "");
            template = template.Replace("{{ICON}}", GetIconDataUri());
            template = template.Replace("{{TITLE}}", Encode(title));
            template = template.Replace("{{MESSAGE}}", Encode(message));
            template = template.Replace("{{DETAIL}}", Encode(string.IsNullOrEmpty(detail) ? "（没有捕获到输出）" : detail.Trim()));
            template = template.Replace("{{LOGPATH}}", Encode(Log.LogPath));
            template = template.Replace("{{DATADIR}}", Encode(Log.DataDirectory));
            return template;
        }

        private static string GetIconDataUri()
        {
            lock (Gate)
            {
                if (_iconDataUri != null) return _iconDataUri;
                try
                {
                    using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("AppIcon.ico"))
                    {
                        if (stream != null)
                        {
                            using (Icon icon = new Icon(stream, new Size(128, 128)))
                            using (Bitmap bitmap = icon.ToBitmap())
                            using (MemoryStream png = new MemoryStream())
                            {
                                bitmap.Save(png, ImageFormat.Png);
                                _iconDataUri = "data:image/png;base64," + Convert.ToBase64String(png.ToArray());
                            }
                        }
                    }
                }
                catch
                {
                }
                if (_iconDataUri == null) _iconDataUri = "";
                return _iconDataUri;
            }
        }

        private static string GetTemplate(string name, ref string cache)
        {
            lock (Gate)
            {
                if (cache != null) return cache;
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                {
                    if (stream == null)
                    {
                        cache = "<!doctype html><html><body><p>Missing resource: " + Encode(name) + "</p></body></html>";
                    }
                    else
                    {
                        using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                        {
                            cache = reader.ReadToEnd();
                        }
                    }
                }
                return cache;
            }
        }

        private static string Encode(string text)
        {
            return WebUtility.HtmlEncode(text ?? "");
        }
    }
}
