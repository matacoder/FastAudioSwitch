using System;
using System.Collections.Generic;

namespace FastAudioSwitch
{
    internal enum SwitchResult
    {
        Switched,
        NothingConfigured,
        NoneAvailable,
        Failed
    }

    // The one rule the whole app is built around: move to the next configured
    // output that is actually plugged in. Shared by the tray, the hotkey and
    // the --toggle command line so all three behave identically.
    internal static class Switcher
    {
        public static HashSet<string> AvailableIds()
        {
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (AudioEndpoint endpoint in AudioDevices.List(DeviceState.Active))
                ids.Add(endpoint.Id);
            return ids;
        }

        public static List<DeviceEntry> UsableDevices(Config config)
        {
            HashSet<string> available = AvailableIds();
            var usable = new List<DeviceEntry>();
            foreach (DeviceEntry entry in config.Devices)
                if (available.Contains(entry.Id))
                    usable.Add(entry);
            return usable;
        }

        // Returns the endpoint it aimed at, which is also the one to name in an
        // error message when the switch itself failed.
        public static DeviceEntry Next(Config config, out SwitchResult result)
        {
            if (config.Devices.Count == 0)
            {
                result = SwitchResult.NothingConfigured;
                return null;
            }

            List<DeviceEntry> usable = UsableDevices(config);
            if (usable.Count == 0)
            {
                result = SwitchResult.NoneAvailable;
                return null;
            }

            string current = AudioDevices.GetDefaultId(ERole.Console);
            int index = -1;
            for (int i = 0; i < usable.Count; i++)
            {
                if (string.Equals(usable[i].Id, current, StringComparison.OrdinalIgnoreCase))
                {
                    index = i;
                    break;
                }
            }

            // Sound is on something the user never listed? Take them to the top
            // of their own list rather than to an arbitrary next entry.
            DeviceEntry target = index < 0 ? usable[0] : usable[(index + 1) % usable.Count];

            result = AudioDevices.SetDefault(target.Id, config.SwitchCommunications)
                ? SwitchResult.Switched
                : SwitchResult.Failed;
            return target;
        }
    }
}
