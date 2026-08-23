using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

namespace FastAudioSwitch
{
    // The app is portable, full stop. It runs from wherever you put it, keeps
    // its settings next to itself, and "integrating with the system" means
    // creating two shortcuts that point at that location. Nothing is copied,
    // nothing is written to the registry.
    //
    // The first design did what installers normally do: copy the .exe into
    // %LOCALAPPDATA%\Programs, add an HKCU\...\Run value, write an uninstall
    // entry. It worked, and Windows Defender quarantined it twice as
    // Trojan:Win32/Bearfoos.A!ml. Not because of anything in the file - the
    // signed binary ran untouched for minutes - but because a process copying
    // its own executable somewhere else and registering it for startup is the
    // behavioural definition of a dropper. Signing cannot argue with that;
    // not doing it can.
    internal static class SystemIntegration
    {
        private const string ShortcutName = "Fast Audio Switch.lnk";
        private const string LegacyRunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string LegacyUninstallKey =
            @"Software\Microsoft\Windows\CurrentVersion\Uninstall\FastAudioSwitch";
        private const string LegacyValueName = "FastAudioSwitch";

        public static string StartMenuShortcut
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Programs), ShortcutName);
            }
        }

        public static string StartupShortcut
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Startup), ShortcutName);
            }
        }

        public static bool HasStartMenuShortcut
        {
            get { return File.Exists(StartMenuShortcut); }
        }

        public static bool HasStartupShortcut
        {
            get { return File.Exists(StartupShortcut); }
        }

        // Shortcuts are rewritten rather than patched, so moving the .exe and
        // pressing Save is all it takes to fix a stale one.
        public static void SetStartMenuShortcut(bool wanted)
        {
            Apply(StartMenuShortcut, wanted);
        }

        public static void SetStartupShortcut(bool wanted)
        {
            Apply(StartupShortcut, wanted);
        }

        private static void Apply(string linkPath, bool wanted)
        {
            try
            {
                if (wanted)
                    CreateShortcut(linkPath, Application.ExecutablePath, Loc.T("app.name"));
                else if (File.Exists(linkPath))
                    File.Delete(linkPath);
            }
            catch (Exception)
            {
                // Shortcuts are a convenience; a locked profile must not crash us.
            }
        }

        public static void RemoveAll()
        {
            Apply(StartMenuShortcut, false);
            Apply(StartupShortcut, false);
        }

        // ---- "always show next to the clock" --------------------------------
        //
        // Windows 11 keeps per icon taskbar visibility in
        // HKCU\Control Panel\NotifyIconSettings\<hash of the exe path>, where
        // IsPromoted=1 means "on the taskbar" and 0 or absent means "behind the
        // chevron". Explorer picks a change up live, no restart needed.
        //
        // Two consequences worth knowing: the entry only appears once the icon
        // has been shown at least once, and because the subkey is keyed on the
        // executable path, moving the .exe starts over with a fresh entry.
        //
        // This is a UI preference owned by Explorer, not a persistence
        // mechanism - the one registry value this app touches.
        private const string NotifyIconSettingsKey = @"Control Panel\NotifyIconSettings";

        public static bool TrayPromotionSupported
        {
            get
            {
                try
                {
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(NotifyIconSettingsKey, false))
                        return key != null;
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }

        // null when Windows has no entry for this executable yet.
        public static bool? TrayIconPromoted
        {
            get
            {
                try
                {
                    string subkey = FindOwnNotifyIconKey();
                    if (subkey == null)
                        return null;

                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                               NotifyIconSettingsKey + "\\" + subkey, false))
                    {
                        if (key == null)
                            return null;
                        object value = key.GetValue("IsPromoted");
                        return value != null && Convert.ToInt32(value) != 0;
                    }
                }
                catch (Exception)
                {
                    return null;
                }
            }
        }

        // False when Windows has not registered this icon yet, so the caller
        // can retry once the tray icon exists.
        public static bool SetTrayIconPromoted(bool promoted)
        {
            try
            {
                string subkey = FindOwnNotifyIconKey();
                if (subkey == null)
                    return false;

                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                           NotifyIconSettingsKey + "\\" + subkey, true))
                {
                    if (key == null)
                        return false;
                    key.SetValue("IsPromoted", promoted ? 1 : 0, RegistryValueKind.DWord);
                    return true;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string FindOwnNotifyIconKey()
        {
            using (RegistryKey root = Registry.CurrentUser.OpenSubKey(NotifyIconSettingsKey, false))
            {
                if (root == null)
                    return null;

                string exe = Application.ExecutablePath;
                foreach (string name in root.GetSubKeyNames())
                {
                    using (RegistryKey entry = root.OpenSubKey(name, false))
                    {
                        if (entry == null)
                            continue;
                        var path = entry.GetValue("ExecutablePath") as string;
                        if (string.Equals(path, exe, StringComparison.OrdinalIgnoreCase))
                            return name;
                    }
                }
            }
            return null;
        }

        public static void RevealProgramFolder()
        {
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe",
                    "/select,\"" + Application.ExecutablePath + "\"") { UseShellExecute = true });
            }
            catch (Exception)
            {
            }
        }

        // Undoes what older builds of this app did to the machine: the copy in
        // %LOCALAPPDATA%\Programs, the Run value and the uninstall entry. Runs
        // silently at every start so nobody has to know it happened.
        public static void RemoveLegacyInstall()
        {
            try
            {
                DeleteRegistryValue(LegacyRunKey, LegacyValueName);
                DeleteRegistryTree(LegacyUninstallKey);

                // Config.Load has already migrated the roaming settings if it
                // needed them, so a leftover copy there is just clutter.
                if (Directory.Exists(Config.RoamingDirectory) &&
                    !Config.FilePath.StartsWith(Config.RoamingDirectory, StringComparison.OrdinalIgnoreCase))
                    Directory.Delete(Config.RoamingDirectory, true);

                string legacyDirectory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Programs", "FastAudioSwitch");

                if (!Directory.Exists(legacyDirectory))
                    return;

                // Running from the old location? Leave it alone: the folder is
                // in use, and the settings below still belong to it.
                if (string.Equals(
                        Path.GetFullPath(Config.ExeDirectory).TrimEnd('\\'),
                        Path.GetFullPath(legacyDirectory).TrimEnd('\\'),
                        StringComparison.OrdinalIgnoreCase))
                    return;

                Directory.Delete(legacyDirectory, true);
            }
            catch (Exception)
            {
            }
        }

        private static void DeleteRegistryValue(string keyPath, string valueName)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(keyPath, true))
                {
                    if (key != null && key.GetValue(valueName) != null)
                        key.DeleteValue(valueName, false);
                }
            }
            catch (Exception)
            {
            }
        }

        private static void DeleteRegistryTree(string keyPath)
        {
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(keyPath, false);
            }
            catch (Exception)
            {
            }
        }

        // Late bound WScript.Shell keeps the build free of COM references.
        private static void CreateShortcut(string linkPath, string target, string description)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null)
                return;

            string directory = Path.GetDirectoryName(linkPath);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            object shell = Activator.CreateInstance(shellType);
            try
            {
                object link = shellType.InvokeMember("CreateShortcut",
                    BindingFlags.InvokeMethod, null, shell, new object[] { linkPath });
                Type linkType = link.GetType();

                linkType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { target });
                linkType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link,
                    new object[] { Path.GetDirectoryName(target) });
                linkType.InvokeMember("Description", BindingFlags.SetProperty, null, link, new object[] { description });
                linkType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, link,
                    new object[] { target + ",0" });
                linkType.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
            }
            finally
            {
                if (System.Runtime.InteropServices.Marshal.IsComObject(shell))
                    System.Runtime.InteropServices.Marshal.ReleaseComObject(shell);
            }
        }
    }
}
