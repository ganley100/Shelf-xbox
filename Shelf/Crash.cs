using System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;

namespace Shelf
{
    /// <summary>
    /// Instead of closing on an error, Shelf shows it on the TV (so it can be photographed) and writes it to
    /// D:\DevelopmentFiles\Shelf\crash.txt (or LocalState\crash.txt).
    /// </summary>
    public static class Crash
    {
        static bool showing;

        public static void Report(Exception e, string where)
        {
            var text = $"Shelf Ultimate Edition {Version()} hit an error ({where}) at {DateTime.Now:yyyy-MM-dd HH:mm:ss}:\n\n{Describe(e)}";
            foreach (var dir in new[] { Storage.XboxRoot, SafeLocal() })
                try { if (dir != null) { Fs.CreateDirectory(dir); Fs.WriteAllText(dir + "\\crash.txt", text); } } catch { }
            try
            {
                if (showing) return;
                showing = true;
                var tb = new TextBlock
                {
                    Text = text + "\n\nTake a photo of this screen and send it. Press the Xbox button to leave.",
                    TextWrapping = TextWrapping.Wrap, FontSize = 20, Foreground = new SolidColorBrush(Windows.UI.Colors.White),
                    IsTextSelectionEnabled = false,
                };
                Window.Current.Content = new ScrollViewer
                {
                    Content = tb, Padding = new Thickness(80, 60, 80, 60),
                    Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0x30, 0x10, 0x10)),
                };
                Window.Current.Activate();
            }
            catch { }
        }

        static string Describe(Exception e)
        {
            var s = "";
            for (var x = e; x != null; x = x.InnerException)
                s += $"{x.GetType().FullName}: {x.Message} (0x{x.HResult:X8})\n{x.StackTrace}\n\n";
            return s.Length > 6000 ? s.Substring(0, 6000) : s;
        }

        static string Version()
        {
            try { var v = Windows.ApplicationModel.Package.Current.Id.Version; return $"{v.Major}.{v.Minor}.{v.Build}.{v.Revision}"; } catch { return ""; }
        }

        static string SafeLocal()
        {
            try { return Windows.Storage.ApplicationData.Current.LocalFolder.Path; } catch { return null; }
        }
    }
}
