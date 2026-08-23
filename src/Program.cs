using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace FastAudioSwitch
{
    internal static class Program
    {
        private const string MutexName = @"Local\FastAudioSwitch.SingleInstance.9E1C";
        private static readonly IntPtr HwndBroadcast = new IntPtr(0xFFFF);

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

        [DllImport("shcore.dll")]
        private static extern int SetProcessDpiAwareness(int value);

        [STAThread]
        private static int Main(string[] args)
        {
            // Shortcut management is scriptable and needs no window.
            if (HasArgument(args, "--register"))
                return RunShortcuts(true);
            if (HasArgument(args, "--unregister") || HasArgument(args, "--uninstall"))
                return RunShortcuts(false);

            bool toggleOnly = HasArgument(args, "--toggle");

            bool createdNew;
            using (var mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    // Already running: hand the request to the live instance.
                    PostMessage(HwndBroadcast,
                        toggleOnly ? TrayApp.ToggleMessage : TrayApp.ShowSettingsMessage,
                        IntPtr.Zero, IntPtr.Zero);
                    return 0;
                }

                // --toggle with nothing running still switches, then exits, so
                // it can be bound in any launcher without keeping the tray icon.
                if (toggleOnly)
                {
                    SwitchResult result;
                    Switcher.Next(Config.Load(), out result);
                    return result == SwitchResult.Switched ? 0 : 1;
                }

                TryEnableDpiAwareness();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += OnThreadException;
                AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;

                Config config = Config.Load();
                Loc.Language = config.Language;

                // Strictly after Load: it may still need to migrate settings
                // out of the roaming folder this is about to delete.
                SystemIntegration.RemoveLegacyInstall();

                // First run, or someone deleted every device from the file.
                if (config.Devices.Count == 0 || HasArgument(args, "--settings"))
                {
                    using (var form = new SettingsForm(config))
                    {
                        if (form.ShowDialog() != DialogResult.OK || form.Result == null)
                            return 0;
                        config = form.Result;
                        Loc.Language = config.Language;
                        config.Save();
                    }
                }

                Application.Run(new TrayApp(config));
                GC.KeepAlive(mutex);
                return 0;
            }
        }

        // Creates or removes the Start menu and autostart shortcuts pointing at
        // wherever this .exe currently lives. Nothing is copied and nothing is
        // written to the registry, which is the whole point of the design.
        private static int RunShortcuts(bool enable)
        {
            try
            {
                SystemIntegration.SetStartMenuShortcut(enable);
                SystemIntegration.SetStartupShortcut(enable);
                if (!enable)
                    SystemIntegration.RemoveLegacyInstall();
                return 0;
            }
            catch (Exception)
            {
                return 1;
            }
        }

        private static bool HasArgument(string[] args, string name)
        {
            foreach (string arg in args)
                if (string.Equals(arg, name, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        private static void TryEnableDpiAwareness()
        {
            try
            {
                SetProcessDpiAwareness(1);   // PROCESS_SYSTEM_DPI_AWARE
            }
            catch (Exception)
            {
                // Pre Windows 8.1, or the manifest already decided for us.
            }
        }

        private static void OnThreadException(object sender, ThreadExceptionEventArgs e)
        {
            Report(e.Exception);
        }

        private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            Report(e.ExceptionObject as Exception);
        }

        private static void Report(Exception exception)
        {
            if (exception == null)
                return;
            MessageBox.Show(exception.ToString(), Loc.T("app.name"),
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
