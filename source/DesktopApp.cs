using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

[assembly: AssemblyTitle(NaiwaDesktop.DesktopApp.ProductName)]
[assembly: AssemblyProduct(NaiwaDesktop.DesktopApp.ProductName)]
[assembly: AssemblyVersion(NaiwaDesktop.DesktopApp.ProductVersion + ".0")]
[assembly: AssemblyInformationalVersion(NaiwaDesktop.DesktopApp.ProductVersion)]

namespace NaiwaDesktop
{
    internal static class DesktopApp
    {
        internal const string ProductName = "奶娃桌宠";
        internal const string ProductVersion = "0.1.6";

        [STAThread]
        private static int Main(string[] args)
        {
            string profile = Option(args, "--profile") ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NaiwaApprovedDesk");
            string preview = Option(args, "--self-check");
            string probe = Option(args, "--desktop-check");
            try
            {
                if (preview != null) return PreviewCheck.Run(preview, Array.IndexOf(args, "--sequence") >= 0);
                // Desktop checks exercise destructive wardrobe actions. Use a
                // unique profile even if the normal pet is already running.
                if (probe != null)
                {
                    string folder = Path.GetDirectoryName(Path.GetFullPath(probe));
                    string sandbox = Path.Combine(folder, "check-profile-" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(sandbox);
                    string seed = Option(args, "--profile");
                    if (seed != null && File.Exists(Path.Combine(seed, "settings.ini")))
                        File.Copy(Path.Combine(seed, "settings.ini"), Path.Combine(sandbox, "settings.ini"));
                    profile = sandbox;
                }
                return OpenDesktop(Path.GetFullPath(profile), Option(args, "--diagnostics"), probe);
            }
            catch (Exception error)
            {
                string folder = preview ?? (probe == null ? profile : Path.GetDirectoryName(Path.GetFullPath(probe)));
                Record(folder, error);
                if (preview == null && probe == null)
                    MessageBox.Show("奶娃启动失败。\n\n" + error.Message, ProductName, MessageBoxButton.OK, MessageBoxImage.Warning);
                return 1;
            }
        }

        private static string Option(string[] args, string name)
        {
            int index = Array.IndexOf(args, name);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }

        private static int OpenDesktop(string profile, string diagnostics, string probe)
        {
            string id;
            string canonical = Path.GetFullPath(Path.Combine(profile, "settings.ini")).ToUpperInvariant();
            using (SHA256 hash = SHA256.Create())
                id = Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(canonical))).Replace('/', '_');

            string channel = @"Local\NaiwaKeyboardDesk." + id;
            using (var request = new EventWaitHandle(false, EventResetMode.AutoReset, channel + ".reveal"))
            using (var gate = new Mutex(false, channel + ".owner"))
            {
                try
                {
                    if (!gate.WaitOne(0))
                    {
                        request.Set();
                        // A window that was already closing cannot service the reveal request.
                        if (!gate.WaitOne(250)) return 0;
                    }
                }
                catch (AbandonedMutexException) { /* This thread now owns the mutex. */ }

                RegisteredWaitHandle signal = null;
                bool released = false;
                Action release = delegate
                {
                    if (released) return;
                    if (signal != null) signal.Unregister(null);
                    gate.ReleaseMutex();
                    released = true;
                };
                try
                {
                    var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                    var window = new PetWindow(profile, diagnostics);
                    app.MainWindow = window;
                    // Stop owning the profile as soon as the window closes, even if
                    // audio or dispatcher shutdown takes longer than expected.
                    window.Closed += delegate { release(); };
                    signal = ThreadPool.RegisterWaitForSingleObject(request, delegate
                    {
                        app.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(window.Reveal));
                    }, null, Timeout.Infinite, false);
                    window.Reveal();
                    if (probe != null) window.QueueCheck(Path.GetFullPath(probe));
                    return app.Run();
                }
                finally { release(); }
            }
        }

        internal static void Record(string folder, Exception error)
        {
            try
            {
                Directory.CreateDirectory(folder);
                File.AppendAllText(Path.Combine(folder, "error.log"), DateTime.Now.ToString("s") + " " + error + Environment.NewLine);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
