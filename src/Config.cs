using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace FastAudioSwitch
{
    // One output the user picked, with the name and badge they gave it.
    internal sealed class DeviceEntry
    {
        public string Id;
        public string Name;
        public string Badge;
        public Color Color;

        public DeviceEntry Clone()
        {
            return new DeviceEntry { Id = Id, Name = Name, Badge = Badge, Color = Color };
        }
    }

    // Plain key=value text file, hand-editable on purpose. Lives next to the
    // .exe; only a read only folder pushes it into the roaming profile.
    internal sealed class Config
    {
        public const string FileName = "FastAudioSwitch.ini";

        public string Language = Loc.DetectSystemLanguage();
        public bool SwitchCommunications = true;
        public bool ShowToast = true;
        public bool HotkeyEnabled;
        public uint HotkeyModifiers;
        public uint HotkeyKey;
        public bool StartWithWindows;
        public bool ShowInStartMenu;

        // Not written to the file: taskbar visibility lives in the registry,
        // where Explorer owns it. This only carries the wish from the settings
        // window to the tray icon on a first run, when Windows has no entry to
        // write to yet.
        public bool? PendingPromoteTrayIcon;
        public List<DeviceEntry> Devices = new List<DeviceEntry>();

        public static readonly Color[] Palette =
        {
            Color.FromArgb(0x3B, 0x82, 0xF6), // blue
            Color.FromArgb(0x10, 0xB9, 0x81), // green
            Color.FromArgb(0xF5, 0x9E, 0x0B), // amber
            Color.FromArgb(0xEF, 0x44, 0x44), // red
            Color.FromArgb(0x8B, 0x5C, 0xF6), // violet
            Color.FromArgb(0x06, 0xB6, 0xD4), // cyan
            Color.FromArgb(0xEC, 0x48, 0x99), // pink
            Color.FromArgb(0x64, 0x74, 0x8B)  // slate
        };

        public static string ExeDirectory
        {
            get { return Path.GetDirectoryName(Application.ExecutablePath); }
        }

        public static string RoamingDirectory
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "FastAudioSwitch");
            }
        }

        // Settings live beside the .exe - that is what portable means. Only a
        // location we cannot write to (a read only share, Program Files) pushes
        // them into the roaming profile instead.
        public static string FilePath
        {
            get
            {
                return IsExeDirectoryWritable()
                    ? Path.Combine(ExeDirectory, FileName)
                    : Path.Combine(RoamingDirectory, FileName);
            }
        }

        // A full profile path is too long for a status line; the shorthand
        // Windows itself uses is both shorter and clearer.
        public static string ShortenPath(string path)
        {
            if (string.IsNullOrEmpty(path))
                return path;

            string[][] folders =
            {
                new[] { Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "%LOCALAPPDATA%" },
                new[] { Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "%APPDATA%" },
                new[] { Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "%USERPROFILE%" }
            };

            foreach (string[] folder in folders)
            {
                if (!string.IsNullOrEmpty(folder[0]) &&
                    path.StartsWith(folder[0], StringComparison.OrdinalIgnoreCase))
                    return folder[1] + path.Substring(folder[0].Length);
            }
            return path;
        }

        public static Config Load()
        {
            string path = FilePath;
            if (File.Exists(path))
                return LoadFrom(path);

            // Builds before 1.1 kept an installed copy's settings in %APPDATA%.
            string legacy = Path.Combine(RoamingDirectory, FileName);
            if (!string.Equals(legacy, path, StringComparison.OrdinalIgnoreCase) && File.Exists(legacy))
            {
                Config migrated = LoadFrom(legacy);
                try
                {
                    migrated.SaveTo(path);
                    File.Delete(legacy);
                }
                catch (Exception)
                {
                }
                return migrated;
            }

            return LoadFrom(path);
        }

        private static bool? _exeDirectoryWritable;

        private static bool IsExeDirectoryWritable()
        {
            if (_exeDirectoryWritable.HasValue)
                return _exeDirectoryWritable.Value;

            bool writable = false;
            try
            {
                string probe = Path.Combine(ExeDirectory, Guid.NewGuid().ToString("N") + ".tmp");
                using (File.Create(probe, 1, FileOptions.DeleteOnClose))
                {
                }
                writable = true;
            }
            catch (Exception)
            {
            }

            _exeDirectoryWritable = writable;
            return writable;
        }

        public static Config LoadFrom(string path)
        {
            var config = new Config();
            try
            {
                if (!File.Exists(path))
                    return config;

                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#' || line[0] == ';')
                        continue;

                    int split = line.IndexOf('=');
                    if (split <= 0)
                        continue;

                    string key = line.Substring(0, split).Trim();
                    string value = line.Substring(split + 1).Trim();

                    switch (key)
                    {
                        case "lang": config.Language = value; break;
                        case "communications": config.SwitchCommunications = value == "1"; break;
                        case "toast": config.ShowToast = value == "1"; break;
                        case "hotkey": config.HotkeyEnabled = value == "1"; break;
                        case "hotkeyModifiers": config.HotkeyModifiers = ParseUInt(value); break;
                        case "hotkeyKey": config.HotkeyKey = ParseUInt(value); break;
                        case "autostart": config.StartWithWindows = value == "1"; break;
                        case "startmenu": config.ShowInStartMenu = value == "1"; break;
                        case "device":
                            var entry = ParseDevice(value);
                            if (entry != null)
                                config.Devices.Add(entry);
                            break;
                    }
                }
            }
            catch (Exception)
            {
                // A damaged file should not stop the app from starting.
            }

            config.Language = config.Language == Loc.Russian ? Loc.Russian : Loc.English;
            return config;
        }

        // device=<endpoint id>|<#rrggbb>|<badge>|<name>
        // The name comes last so it may contain anything but a line break.
        private static DeviceEntry ParseDevice(string value)
        {
            string[] parts = value.Split(new[] { '|' }, 4);
            if (parts.Length < 4 || parts[0].Length == 0)
                return null;

            return new DeviceEntry
            {
                Id = parts[0],
                Color = ParseColor(parts[1], Palette[0]),
                Badge = parts[2],
                Name = parts[3]
            };
        }

        public void Save()
        {
            SaveTo(FilePath);
        }

        public void SaveTo(string path)
        {
            string directory = System.IO.Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            var text = new StringBuilder();
            text.AppendLine("# Fast Audio Switch settings. Safe to edit by hand.");
            text.AppendLine("lang=" + Language);
            text.AppendLine("communications=" + (SwitchCommunications ? "1" : "0"));
            text.AppendLine("toast=" + (ShowToast ? "1" : "0"));
            text.AppendLine("hotkey=" + (HotkeyEnabled ? "1" : "0"));
            text.AppendLine("hotkeyModifiers=" + HotkeyModifiers.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("hotkeyKey=" + HotkeyKey.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("autostart=" + (StartWithWindows ? "1" : "0"));
            text.AppendLine("startmenu=" + (ShowInStartMenu ? "1" : "0"));
            text.AppendLine("# device=<endpoint id>|<colour>|<badge>|<name>");
            foreach (DeviceEntry device in Devices)
            {
                text.AppendLine("device=" + device.Id
                    + "|" + FormatColor(device.Color)
                    + "|" + Sanitize(device.Badge)
                    + "|" + Sanitize(device.Name));
            }

            File.WriteAllText(path, text.ToString(), new UTF8Encoding(true));
        }

        private static string Sanitize(string value)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;
            return value.Replace("|", "/").Replace("\r", " ").Replace("\n", " ").Trim();
        }

        private static uint ParseUInt(string value)
        {
            uint parsed;
            return uint.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) ? parsed : 0;
        }

        public static string FormatColor(Color color)
        {
            return "#" + color.R.ToString("X2") + color.G.ToString("X2") + color.B.ToString("X2");
        }

        public static Color ParseColor(string value, Color fallback)
        {
            try
            {
                if (!string.IsNullOrEmpty(value) && value[0] == '#' && value.Length == 7)
                {
                    int rgb = int.Parse(value.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
                }
            }
            catch (Exception)
            {
            }
            return fallback;
        }

        public Config Clone()
        {
            var copy = (Config)MemberwiseClone();
            copy.Devices = new List<DeviceEntry>();
            foreach (DeviceEntry device in Devices)
                copy.Devices.Add(device.Clone());
            return copy;
        }
    }
}
